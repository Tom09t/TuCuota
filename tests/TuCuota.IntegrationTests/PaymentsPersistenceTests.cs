using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Payments.Persistence;

namespace TuCuota.IntegrationTests;

public sealed class PaymentsPersistenceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota_r5_payments").WithUsername("postgres").WithPassword("integration-admin-only").Build();

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await using (var connection = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await connection.OpenAsync();
            await using var command = new NpgsqlCommand("CREATE ROLE tucuota_app LOGIN PASSWORD 'integration-app-only'", connection);
            await command.ExecuteNonQueryAsync();
        }
        await using var db = CreateDb(TenantContext.Global(), administrator: true);
        await db.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    [Trait("SPEC", "SPEC-004")]
    [Trait("ADR", "ADR-0007;ADR-0010")]
    [Trait("AC", "AC-004-11")]
    public async Task PaymentsAreRlsIsolatedAndAppendOnly()
    {
        var ct = TestContext.Current.CancellationToken;
        var clubA = Guid.NewGuid(); var disciplineA = Guid.NewGuid(); var otherDiscipline = Guid.NewGuid();
        var tenantA = new TenantContext(); tenantA.SetDiscipline(clubA, disciplineA);
        var paymentId = Guid.NewGuid();
        await using (var db = CreateDb(tenantA))
        {
            await BeginScope(db, clubA, disciplineA);
            db.Payments.Add(new Payment
            {
                Id = paymentId, ClubId = clubA, DisciplineId = disciplineA, Origin = PaymentOrigins.External, Method = ExternalPaymentMethods.Cash,
                PaidOn = new DateOnly(2027, 1, 5), Amount = 100m, Currency = "ARS", Status = PaymentStatuses.Confirmed, RegisteredBy = "test",
                RegisteredByRole = "DisciplineAdministrator", RegisteredAt = DateTimeOffset.UtcNow, IdempotencyKey = "persist-0001", RequestHash = "hash",
            });
            db.Allocations.Add(new PaymentAllocation
            {
                Id = Guid.NewGuid(), PaymentId = paymentId, ClubId = clubA, DisciplineId = disciplineA, FeeId = Guid.NewGuid(),
                EnrollmentId = Guid.NewGuid(), Period = new DateOnly(2027, 1, 1), FeeAmount = 100m, LateCharge = 0m, Amount = 100m, Currency = "ARS",
            });
            await db.SaveChangesAsync(ct); await db.Database.CommitTransactionAsync(ct);
        }

        var otherTenant = new TenantContext(); otherTenant.SetDiscipline(clubA, otherDiscipline);
        await using (var db = CreateDb(otherTenant))
        {
            await BeginScope(db, clubA, otherDiscipline);
            Assert.Empty(await db.Payments.IgnoreQueryFilters().ToListAsync(ct));
            Assert.Empty(await db.Allocations.IgnoreQueryFilters().ToListAsync(ct));
            await db.Database.CommitTransactionAsync(ct);
        }

        await using (var db = CreateDb(tenantA))
        {
            await BeginScope(db, clubA, disciplineA);
            var exception = await Assert.ThrowsAnyAsync<Exception>(() =>
                db.Database.ExecuteSqlInterpolatedAsync($"UPDATE payments.payments SET \"Notes\" = 'x' WHERE \"Id\" = {paymentId}", ct));
            Assert.True(exception is PostgresException || exception.InnerException is PostgresException);
        }
    }

    private PaymentsDbContext CreateDb(TenantContext tenant, bool administrator = false)
    {
        var connection = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString());
        if (!administrator) { connection.Username = "tucuota_app"; connection.Password = "integration-app-only"; }
        return new PaymentsDbContext(new DbContextOptionsBuilder<PaymentsDbContext>()
            .UseNpgsql(connection.ConnectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "payments")).Options, tenant);
    }

    private static async Task BeginScope(PaymentsDbContext db, Guid clubId, Guid disciplineId)
    {
        await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {disciplineId.ToString()}, true)", TestContext.Current.CancellationToken);
    }
}
