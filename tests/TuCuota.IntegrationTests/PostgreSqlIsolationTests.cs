using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Npgsql;
using System.Net.Http.Json;
using Testcontainers.PostgreSql;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Guardians;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Notifications.Persistence;
using TuCuota.Modules.Access.Reliability;
using TuCuota.Modules.Access.Identity;
using TuCuota.Modules.Access.Clubs;

namespace TuCuota.IntegrationTests;

public sealed class PostgreSqlIsolationTests : IAsyncLifetime
{
    private const string ApplicationRole = "tucuota_app";
    private const string ApplicationPassword = "integration-only";
    private static readonly Guid ClubA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ClubB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota")
        .WithUsername("postgres")
        .WithPassword("integration-admin-only")
        .Build();

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();

        await using var db = CreateDbContext(_postgres.GetConnectionString(), ClubA);
        await db.Database.MigrateAsync();

        await db.Database.ExecuteSqlRawAsync($$"""
            CREATE ROLE {{ApplicationRole}} LOGIN PASSWORD '{{ApplicationPassword}}' NOSUPERUSER NOCREATEDB NOCREATEROLE NOINHERIT;
            GRANT USAGE ON SCHEMA access TO {{ApplicationRole}};
            GRANT SELECT, INSERT, UPDATE, DELETE ON access.tenant_boundary_probes TO {{ApplicationRole}};
            GRANT SELECT, INSERT, UPDATE, DELETE ON access.outbox_messages TO {{ApplicationRole}};
            GRANT SELECT, INSERT, UPDATE, DELETE ON access.inbox_messages TO {{ApplicationRole}};
            GRANT SELECT, INSERT, UPDATE, DELETE ON access.idempotency_records TO {{ApplicationRole}};
            GRANT SELECT, INSERT ON access.functional_audit_events TO {{ApplicationRole}};
            GRANT SELECT, INSERT, UPDATE ON access.password_recovery_tokens TO {{ApplicationRole}};
            GRANT SELECT, INSERT, UPDATE ON access.disciplines TO {{ApplicationRole}};
            GRANT SELECT, INSERT, UPDATE ON access.administrative_accounts TO {{ApplicationRole}};
            GRANT SELECT, INSERT, UPDATE ON access.tenant_administrative_sessions TO {{ApplicationRole}};
            GRANT SELECT, INSERT, UPDATE ON access.guardians, access.guardian_otp_challenges, access.guardian_sessions TO {{ApplicationRole}};
            """);
    }

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-01")]
    public async Task RlsDeniesCrossClubReadsAndWrites()
    {
        await InsertProbeAsync(ClubA, ClubA);

        Assert.Equal(1, await CountVisibleProbesAsync(ClubA));
        Assert.Equal(0, await CountVisibleProbesAsync(ClubB));

        var exception = await Assert.ThrowsAsync<PostgresException>(() => InsertProbeAsync(ClubB, ClubA));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
    }

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-12")]
    public async Task PasswordRecoveryTokensAreIsolatedByPostgreSqlRls()
    {
        await using (var db = CreateDbContext(_postgres.GetConnectionString(), ClubA))
        {
            var now = DateTimeOffset.UtcNow;
            var accountA = NewAccount(ClubA, "a@example.test", now);
            var accountB = NewAccount(ClubB, "b@example.test", now);
            db.AdministrativeAccounts.AddRange(accountA, accountB);
            db.PasswordRecoveryTokens.AddRange(
                NewRecoveryToken(ClubA, accountA.Id, new string('A', 64), now),
                NewRecoveryToken(ClubB, accountB.Id, new string('B', 64), now));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(1, await CountVisibleRecoveryTokensAsync(ClubA));
        Assert.Equal(1, await CountVisibleRecoveryTokensAsync(ClubB));
    }

    [Fact]
    [Trait("SPEC", "SPEC-001")]
    [Trait("AC", "AC-001-02")]
    [Trait("AC", "AC-001-12")]
    public async Task R2DisciplineAccountAndSessionTablesAreIsolatedByPostgreSqlRls()
    {
        Guid accountAId;
        Guid accountBId;
        await using (var db = CreateDbContext(_postgres.GetConnectionString(), ClubA))
        {
            var now = DateTimeOffset.UtcNow;
            var accountA = NewAccount(ClubA, "rls-a@example.test", now);
            var accountB = NewAccount(ClubB, "rls-b@example.test", now);
            accountAId = accountA.Id;
            accountBId = accountB.Id;
            db.Disciplines.AddRange(
                NewDiscipline(ClubA, "Fútbol A", "futbol-a", now),
                NewDiscipline(ClubB, "Fútbol B", "futbol-b", now));
            db.AdministrativeAccounts.AddRange(accountA, accountB);
            db.TenantAdministrativeSessions.AddRange(
                NewTenantSession(ClubA, accountAId, accountA.SecurityStamp, now),
                NewTenantSession(ClubB, accountBId, accountB.SecurityStamp, now));
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(1, await CountVisibleR2RowsAsync(ClubA, "disciplines"));
        Assert.Equal(1, await CountVisibleR2RowsAsync(ClubB, "disciplines"));
        Assert.Equal(1, await CountVisibleR2RowsAsync(ClubA, "accounts"));
        Assert.Equal(1, await CountVisibleR2RowsAsync(ClubB, "accounts"));
        Assert.Equal(1, await CountVisibleR2RowsAsync(ClubA, "sessions"));
        Assert.Equal(1, await CountVisibleR2RowsAsync(ClubB, "sessions"));

        var crossTenantInsert = await Assert.ThrowsAsync<PostgresException>(() => InsertDisciplineAsync(ClubA, ClubB));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, crossTenantInsert.SqlState);
    }

    [Fact]
    [Trait("ADR", "ADR-0003")]
    [Trait("ADR", "ADR-0013")]
    public async Task ApiReportsPostgreSqlReadinessThroughTheTechnicalContract()
    {
        await using var factory = new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder => builder.UseSetting(
                "ConnectionStrings:PostgreSql",
                _postgres.GetConnectionString()));
        using var client = factory.CreateClient();

        var cancellationToken = TestContext.Current.CancellationToken;
        var persistence = await client.GetFromJsonAsync<PersistenceStatusResponse>(
            "/api/system/persistence",
            cancellationToken);
        var readiness = await client.GetFromJsonAsync<HealthStatusResponse>(
            "/health/ready",
            cancellationToken);

        Assert.NotNull(persistence);
        Assert.True(persistence.Configured);
        Assert.True(persistence.CanConnect);
        Assert.Equal("access", persistence.Schema);
        Assert.NotNull(readiness);
        Assert.Equal("healthy", readiness.Status);
        Assert.Equal("healthy", readiness.Checks["postgresql"]);
    }

    [Fact]
    [Trait("ADR", "ADR-0011")]
    [Trait("ADR", "ADR-0012")]
    public async Task ConcurrentOutboxClaimersReceiveDifferentMessages()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await InsertOutboxMessageAsync(Guid.NewGuid());
        await InsertOutboxMessageAsync(Guid.NewGuid());

        var firstClaimer = new PostgreSqlOutboxClaimer(
            ApplicationConnectionString(),
            TenantContext.ForClub(ClubA));
        var secondClaimer = new PostgreSqlOutboxClaimer(
            ApplicationConnectionString(),
            TenantContext.ForClub(ClubA));

        var claims = await Task.WhenAll(
            firstClaimer.ClaimAsync("worker-a", 1, TimeSpan.FromMinutes(1), cancellationToken),
            secondClaimer.ClaimAsync("worker-b", 1, TimeSpan.FromMinutes(1), cancellationToken));

        Assert.Single(claims[0]);
        Assert.Single(claims[1]);
        Assert.NotEqual(claims[0][0].MessageId, claims[1][0].MessageId);
        Assert.All(claims.SelectMany(claim => claim), claim => Assert.Equal(1, claim.AttemptCount));
    }

    [Fact]
    [Trait("ADR", "ADR-0011")]
    public async Task InboxAndIdempotencyConstraintsRejectDuplicates()
    {
        var messageId = Guid.NewGuid();
        await InsertInboxMessageAsync(messageId);
        var inboxConflict = await Assert.ThrowsAsync<PostgresException>(() => InsertInboxMessageAsync(messageId));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, inboxConflict.SqlState);

        await InsertIdempotencyRecordAsync(Guid.NewGuid(), "technical-probe");
        var idempotencyConflict = await Assert.ThrowsAsync<PostgresException>(
            () => InsertIdempotencyRecordAsync(Guid.NewGuid(), "technical-probe"));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, idempotencyConflict.SqlState);
    }

    [Fact]
    [Trait("ADR", "ADR-0011")]
    public async Task ExplicitVersionRejectsStaleUpdates()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var probeId = Guid.NewGuid();
        await using (var setup = CreateDbContext(_postgres.GetConnectionString(), ClubA))
        {
            setup.TenantBoundaryProbes.Add(new TenantBoundaryProbe(probeId, ClubA, DateTimeOffset.UtcNow));
            await setup.SaveChangesAsync(cancellationToken);
        }

        await using var first = CreateDbContext(_postgres.GetConnectionString(), ClubA);
        await using var second = CreateDbContext(_postgres.GetConnectionString(), ClubA);
        var firstCopy = await first.TenantBoundaryProbes.SingleAsync(
            probe => probe.Id == probeId,
            cancellationToken);
        var staleCopy = await second.TenantBoundaryProbes.SingleAsync(
            probe => probe.Id == probeId,
            cancellationToken);

        firstCopy.Touch(DateTimeOffset.UtcNow.AddMinutes(1));
        await first.SaveChangesAsync(cancellationToken);
        staleCopy.Touch(DateTimeOffset.UtcNow.AddMinutes(2));

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(
            () => second.SaveChangesAsync(cancellationToken));
    }

    [Fact]
    [Trait("ADR", "ADR-0013")]
    public async Task FunctionalAuditIsTenantScopedAndAppendOnly()
    {
        var auditId = Guid.NewGuid();
        await InsertAuditAsync(ClubA, ClubA, auditId);

        Assert.Equal(1, await CountVisibleAuditsAsync(ClubA));
        Assert.Equal(0, await CountVisibleAuditsAsync(ClubB));

        var crossTenantInsert = await Assert.ThrowsAsync<PostgresException>(
            () => InsertAuditAsync(ClubA, ClubB, Guid.NewGuid()));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, crossTenantInsert.SqlState);

        var update = await Assert.ThrowsAsync<PostgresException>(() => ExecuteTenantCommandAsync(
            "UPDATE access.functional_audit_events SET \"Result\" = 'changed' WHERE \"AuditId\" = $2",
            auditId));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, update.SqlState);

        var delete = await Assert.ThrowsAsync<PostgresException>(() => ExecuteTenantCommandAsync(
            "DELETE FROM access.functional_audit_events WHERE \"AuditId\" = $2",
            auditId));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, delete.SqlState);
    }

    [Fact]
    [Trait("ADR", "ADR-0013")]
    public async Task AuditFailureRollsBackTheAuditedChange()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var duplicateAuditId = Guid.NewGuid();
        var probeId = Guid.NewGuid();
        await InsertAuditAsync(ClubA, ClubA, duplicateAuditId);

        await using var connection = new NpgsqlConnection(ApplicationConnectionString());
        await connection.OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await SetTenantAsync(connection, transaction, ClubA);

        await using (var probe = new NpgsqlCommand(
            "INSERT INTO access.tenant_boundary_probes (\"Id\", \"ClubId\", \"CreatedAt\") VALUES ($1, $2, CURRENT_TIMESTAMP)",
            connection,
            transaction))
        {
            probe.Parameters.AddWithValue(probeId);
            probe.Parameters.AddWithValue(ClubA);
            await probe.ExecuteNonQueryAsync(cancellationToken);
        }

        var conflict = await Assert.ThrowsAsync<PostgresException>(
            () => ExecuteAuditInsertAsync(connection, transaction, ClubA, duplicateAuditId));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, conflict.SqlState);
        await transaction.RollbackAsync(cancellationToken);

        await using var verification = CreateDbContext(_postgres.GetConnectionString(), ClubA);
        Assert.False(await verification.TenantBoundaryProbes.AnyAsync(
            probe => probe.Id == probeId,
            cancellationToken));
    }

    private async Task InsertProbeAsync(Guid sessionClubId, Guid rowClubId)
    {
        await using var connection = new NpgsqlConnection(ApplicationConnectionString());
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetTenantAsync(connection, transaction, sessionClubId);

        await using var command = new NpgsqlCommand(
            "INSERT INTO access.tenant_boundary_probes (\"Id\", \"ClubId\", \"CreatedAt\") VALUES ($1, $2, $3)",
            connection,
            transaction);
        command.Parameters.AddWithValue(Guid.NewGuid());
        command.Parameters.AddWithValue(rowClubId);
        command.Parameters.AddWithValue(DateTimeOffset.UtcNow);
        await command.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
    }

    private async Task InsertOutboxMessageAsync(Guid messageId)
    {
        await ExecuteTenantCommandAsync("""
            INSERT INTO access.outbox_messages
                ("MessageId", "ClubId", "MessageType", "Payload", "OccurredAt", "AvailableAt",
                 "AttemptCount", "CorrelationId")
            VALUES ($2, $1, 'technical.probe', '{}'::jsonb, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP, 0, 'r1-durable-test')
            """, messageId);
    }

    private async Task InsertInboxMessageAsync(Guid messageId)
    {
        await ExecuteTenantCommandAsync("""
            INSERT INTO access.inbox_messages
                ("Consumer", "MessageId", "ClubId", "PayloadHash", "ReceivedAt", "AttemptCount", "CorrelationId")
            VALUES ('technical-consumer', $2, $1, 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa',
                    CURRENT_TIMESTAMP, 0, 'r1-durable-test')
            """, messageId);
    }

    private async Task InsertIdempotencyRecordAsync(Guid id, string key)
    {
        await ExecuteTenantCommandAsync("""
            INSERT INTO access.idempotency_records
                ("Id", "ClubId", "OperationScope", "Key", "RequestHash", "Status", "CreatedAt", "ExpiresAt", "CorrelationId")
            VALUES ($2, $1, 'technical-operation', $3,
                    'bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb',
                    'started', CURRENT_TIMESTAMP, CURRENT_TIMESTAMP + INTERVAL '1 day', 'r1-durable-test')
            """, id, key);
    }

    private async Task InsertAuditAsync(Guid sessionClubId, Guid rowClubId, Guid auditId)
    {
        await using var connection = new NpgsqlConnection(ApplicationConnectionString());
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetTenantAsync(connection, transaction, sessionClubId);
        await ExecuteAuditInsertAsync(connection, transaction, rowClubId, auditId);
        await transaction.CommitAsync();
    }

    private static async Task ExecuteAuditInsertAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid clubId,
        Guid auditId)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO access.functional_audit_events
                ("AuditId", "OccurredAt", "ClubId", "ActorId", "ActorType", "Module", "Action",
                 "ResourceType", "ResourceId", "Result", "CorrelationId", "Channel", "SchemaVersion")
            VALUES ($1, CURRENT_TIMESTAMP, $2, 'technical-actor', 'technical', 'Access', 'technical.probe',
                    'TenantBoundaryProbe', 'technical-resource', 'succeeded', 'r1-audit-test', 'integration', 1)
            """, connection, transaction);
        command.Parameters.AddWithValue(auditId);
        command.Parameters.AddWithValue(clubId);
        await command.ExecuteNonQueryAsync();
    }

    private async Task ExecuteTenantCommandAsync(string sql, params object[] values)
    {
        await using var connection = new NpgsqlConnection(ApplicationConnectionString());
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetTenantAsync(connection, transaction, ClubA);
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue(ClubA);
        foreach (var value in values)
        {
            command.Parameters.AddWithValue(value);
        }
        await command.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
    }

    private async Task<long> CountVisibleProbesAsync(Guid sessionClubId)
    {
        await using var connection = new NpgsqlConnection(ApplicationConnectionString());
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetTenantAsync(connection, transaction, sessionClubId);

        await using var command = new NpgsqlCommand(
            "SELECT COUNT(*) FROM access.tenant_boundary_probes",
            connection,
            transaction);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> CountVisibleAuditsAsync(Guid sessionClubId)
    {
        await using var connection = new NpgsqlConnection(ApplicationConnectionString());
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetTenantAsync(connection, transaction, sessionClubId);
        await using var command = new NpgsqlCommand(
            "SELECT COUNT(*) FROM access.functional_audit_events",
            connection,
            transaction);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    [Fact]
    [Trait("SPEC", "SPEC-016")]
    [Trait("AC", "AC-016-01;AC-016-16")]
    public async Task GuardianIdentityOtpAndSessionTablesAreIsolatedByPostgreSqlRls()
    {
        var now = DateTimeOffset.UtcNow;
        await using (var db = CreateDbContext(_postgres.GetConnectionString(), ClubA))
        {
            foreach (var club in new[] { ClubA, ClubB })
            {
                var guardian = new Guardian { Id = Guid.NewGuid(), ClubId = club, FullName = "Responsable", Email = "r@example.test",
                    NormalizedEmail = "R@EXAMPLE.TEST", CreatedAt = now, CreatedBy = "integration", UpdatedAt = now };
                db.Guardians.Add(guardian);
                db.GuardianOtpChallenges.Add(new GuardianOtpChallenge { Id = Guid.NewGuid(), ClubId = club, GuardianId = guardian.Id,
                    DniHash = new string('d', 64), CodeHash = new string('c', 64), CreatedAt = now, ExpiresAt = now.AddMinutes(10), FailedAttempts = 0 });
                db.GuardianSessions.Add(new GuardianSession { Id = Guid.NewGuid(), ClubId = club, GuardianId = guardian.Id, CreatedAt = now,
                    LastSeenAt = now, ExpiresAt = now.AddHours(8) });
            }
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        foreach (var table in new[] { "guardians", "guardian_otp_challenges", "guardian_sessions" })
        {
            Assert.Equal(1, await CountVisibleGuardianRowsAsync(ClubA, table));
            Assert.Equal(1, await CountVisibleGuardianRowsAsync(ClubB, table));
        }
        await using var connection = new NpgsqlConnection(ApplicationConnectionString());
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await SetTenantAsync(connection, transaction, ClubA);
        await using var insert = new NpgsqlCommand("""
            INSERT INTO access.guardians ("Id", "ClubId", "FullName", "Email", "NormalizedEmail", "CreatedAt", "CreatedBy", "UpdatedAt")
            VALUES ($1, $2, 'Cruzado', 'x@example.test', 'X@EXAMPLE.TEST', CURRENT_TIMESTAMP, 'integration', CURRENT_TIMESTAMP)
            """, connection, transaction);
        insert.Parameters.AddWithValue(Guid.NewGuid()); insert.Parameters.AddWithValue(ClubB);
        var exception = await Assert.ThrowsAsync<PostgresException>(() => insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, exception.SqlState);
    }

    [Fact]
    [Trait("SPEC", "SPEC-013")]
    public async Task NotificationDeliveriesAndPreferencesAreIsolatedByPostgreSqlRls()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var notifications = new NotificationsDbContext(new DbContextOptionsBuilder<NotificationsDbContext>().UseNpgsql(_postgres.GetConnectionString(),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "notifications")).Options, TenantContext.Global()))
        {
            await notifications.Database.MigrateAsync(ct);
            await notifications.Database.ExecuteSqlRawAsync($$"""
                GRANT USAGE ON SCHEMA notifications TO {{ApplicationRole}};
                GRANT SELECT, INSERT ON notifications.deliveries TO {{ApplicationRole}};
                GRANT SELECT, INSERT, UPDATE ON notifications.preferences TO {{ApplicationRole}};
                """, ct);
        }
        await using (var owner = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await owner.OpenAsync(ct);
            await using var insert = new NpgsqlCommand("""
                INSERT INTO notifications.deliveries ("Id", "ClubId", "Type", "RecipientId", "RecipientMasked", "Channel", "Status", "CreatedAt")
                VALUES (gen_random_uuid(), $1, 'payment.external.registered', gen_random_uuid(), 'a***@x.test', 'test-mailbox', 'Delivered', now()),
                       (gen_random_uuid(), $2, 'payment.external.registered', gen_random_uuid(), 'b***@x.test', 'test-mailbox', 'Delivered', now())
                """, owner);
            insert.Parameters.AddWithValue(ClubA); insert.Parameters.AddWithValue(ClubB);
            await insert.ExecuteNonQueryAsync(ct);
        }
        foreach (var club in new[] { ClubA, ClubB })
        {
            await using var connection = new NpgsqlConnection(ApplicationConnectionString());
            await connection.OpenAsync(ct);
            await using var transaction = await connection.BeginTransactionAsync(ct);
            await SetTenantAsync(connection, transaction, club);
            await using var count = new NpgsqlCommand("SELECT COUNT(*) FROM notifications.deliveries", connection, transaction);
            Assert.Equal(1L, await count.ExecuteScalarAsync(ct));
            await using var update = new NpgsqlCommand("UPDATE notifications.deliveries SET \"Status\" = 'NotDelivered'", connection, transaction);
            await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync(ct));
        }
    }

    private async Task<long> CountVisibleGuardianRowsAsync(Guid sessionClubId, string table)
    {
        await using var connection = new NpgsqlConnection(ApplicationConnectionString());
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetTenantAsync(connection, transaction, sessionClubId);
        await using var command = new NpgsqlCommand($"SELECT COUNT(*) FROM access.{table}", connection, transaction);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> CountVisibleRecoveryTokensAsync(Guid sessionClubId)
    {
        await using var connection = new NpgsqlConnection(ApplicationConnectionString());
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetTenantAsync(connection, transaction, sessionClubId);
        await using var command = new NpgsqlCommand("SELECT COUNT(*) FROM access.password_recovery_tokens", connection, transaction);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task<long> CountVisibleR2RowsAsync(Guid sessionClubId, string surface)
    {
        var sql = surface switch
        {
            "disciplines" => "SELECT COUNT(*) FROM access.disciplines",
            "accounts" => "SELECT COUNT(*) FROM access.administrative_accounts",
            "sessions" => "SELECT COUNT(*) FROM access.tenant_administrative_sessions",
            _ => throw new ArgumentOutOfRangeException(nameof(surface)),
        };
        await using var connection = new NpgsqlConnection(ApplicationConnectionString());
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetTenantAsync(connection, transaction, sessionClubId);
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        return (long)(await command.ExecuteScalarAsync())!;
    }

    private async Task InsertDisciplineAsync(Guid sessionClubId, Guid rowClubId)
    {
        await using var connection = new NpgsqlConnection(ApplicationConnectionString());
        await connection.OpenAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await SetTenantAsync(connection, transaction, sessionClubId);
        await using var command = new NpgsqlCommand("""
            INSERT INTO access.disciplines
                ("Id", "ClubId", "Name", "Slug", "IsActive", "CreatedAt", "UpdatedAt")
            VALUES ($1, $2, 'Cross tenant', 'cross-tenant', TRUE, CURRENT_TIMESTAMP, CURRENT_TIMESTAMP)
            """, connection, transaction);
        command.Parameters.AddWithValue(Guid.NewGuid());
        command.Parameters.AddWithValue(rowClubId);
        await command.ExecuteNonQueryAsync();
    }

    private static AdministrativeAccount NewAccount(Guid clubId, string email, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(), ClubId = clubId, Email = email, NormalizedEmail = email.ToUpperInvariant(),
        PasswordHash = "integration-only", SecurityStamp = Guid.NewGuid().ToString("N"), Role = "Delegate",
        IsActive = true, CreatedAt = now,
    };

    private static PasswordRecoveryToken NewRecoveryToken(Guid clubId, Guid accountId, string hash, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(), ClubId = clubId, AccountId = accountId, TokenHash = hash,
        CreatedAt = now, ExpiresAt = now.AddMinutes(30),
    };

    private static Discipline NewDiscipline(Guid clubId, string name, string slug, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(), ClubId = clubId, Name = name, Slug = slug, IsActive = true,
        CreatedAt = now, UpdatedAt = now,
    };

    private static TenantAdministrativeSession NewTenantSession(
        Guid clubId, Guid accountId, string securityStamp, DateTimeOffset now) => new()
    {
        Id = Guid.NewGuid(), ClubId = clubId, AccountId = accountId, SecurityStamp = securityStamp,
        CreatedAt = now, ExpiresAt = now.AddHours(8),
    };

    private static async Task SetTenantAsync(
        NpgsqlConnection connection,
        NpgsqlTransaction transaction,
        Guid clubId)
    {
        await using var command = new NpgsqlCommand(
            "SELECT set_config('app.club_id', $1, true)",
            connection,
            transaction);
        command.Parameters.AddWithValue(clubId.ToString());
        await command.ExecuteNonQueryAsync();
    }

    private string ApplicationConnectionString()
    {
        var builder = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString())
        {
            Username = ApplicationRole,
            Password = ApplicationPassword,
            Pooling = false,
        };
        return builder.ConnectionString;
    }

    private static AccessDbContext CreateDbContext(string connectionString, Guid clubId)
    {
        var options = new DbContextOptionsBuilder<AccessDbContext>()
            .UseNpgsql(connectionString, npgsql =>
                npgsql.MigrationsHistoryTable("__ef_migrations_history", "access"))
            .Options;
        return new AccessDbContext(options, TenantContext.ForClub(clubId));
    }
}
