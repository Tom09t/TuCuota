using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Billing.Services;

namespace TuCuota.IntegrationTests;

public sealed class BillingPersistenceTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota_r4").WithUsername("postgres").WithPassword("integration-admin-only").Build();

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
    [Trait("SPEC", "SPEC-003")]
    [Trait("AC", "AC-003-09;AC-003-10;AC-003-12;AC-003-18;AC-002-09;AC-002-11")]
    public async Task GenerationIsIdempotentHistoricalAndRlsIsolated()
    {
        var clubA = Guid.NewGuid(); var disciplineA = Guid.NewGuid(); var clubB = Guid.NewGuid(); var disciplineB = Guid.NewGuid();
        var category = Guid.NewGuid(); var enrollment = Guid.NewGuid(); var period = new DateOnly(2027, 2, 1);
        var tenantA = new TenantContext(); tenantA.SetDiscipline(clubA, disciplineA);
        await using (var db = CreateDb(tenantA))
        {
            await BeginScope(db, clubA, disciplineA);
            var now = DateTimeOffset.UtcNow;
            db.Configurations.Add(new DisciplineBillingConfiguration { Id = Guid.NewGuid(), ClubId = clubA, DisciplineId = disciplineA,
                GenerationDay = 31, DueDay = 31, TimeZoneId = "America/Argentina/Buenos_Aires", Version = 1, CreatedAt = now, UpdatedAt = now });
            db.CategoryPrices.Add(new CategoryPriceVersion { Id = Guid.NewGuid(), ClubId = clubA, DisciplineId = disciplineA,
                CategoryId = category, Amount = 25000.25m, Currency = "ARS", EffectiveFrom = period, ChangedBy = "test", CreatedAt = now });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken); await db.Database.CommitTransactionAsync(TestContext.Current.CancellationToken);
        }
        await using (var db = CreateDb(tenantA))
        {
            await BeginScope(db, clubA, disciplineA); var service = new FeeGenerationService(db);
            var first = await service.GenerateAsync(clubA, disciplineA, period, DateTimeOffset.UtcNow,
                [new BillingEnrollmentSnapshot(enrollment, category)], "test-correlation", TestContext.Current.CancellationToken);
            await db.Database.CommitTransactionAsync(TestContext.Current.CancellationToken);
            Assert.Equal(1, first.GeneratedCount);
        }
        await using (var db = CreateDb(tenantA))
        {
            await BeginScope(db, clubA, disciplineA); var service = new FeeGenerationService(db);
            var repeated = await service.GenerateAsync(clubA, disciplineA, period, DateTimeOffset.UtcNow,
                [new BillingEnrollmentSnapshot(enrollment, category)], "test-correlation", TestContext.Current.CancellationToken);
            Assert.Equal(1, repeated.GeneratedCount); Assert.Single(await db.Fees.ToListAsync(TestContext.Current.CancellationToken));
            var fee = await db.Fees.SingleAsync(TestContext.Current.CancellationToken);
            Assert.Equal(new DateOnly(2027, 2, 28), fee.DueDate); Assert.Equal(25000.25m, fee.Amount);
            await db.Database.CommitTransactionAsync(TestContext.Current.CancellationToken);
        }
        var tenantB = new TenantContext(); tenantB.SetDiscipline(clubB, disciplineB);
        await using (var db = CreateDb(tenantB))
        {
            await BeginScope(db, clubB, disciplineB);
            Assert.Empty(await db.Fees.IgnoreQueryFilters().ToListAsync(TestContext.Current.CancellationToken));
            Assert.Empty(await db.AuditEvents.IgnoreQueryFilters().ToListAsync(TestContext.Current.CancellationToken));
            await db.Database.CommitTransactionAsync(TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    [Trait("SPEC", "SPEC-003")]
    [Trait("AC", "AC-003-09;AC-003-10")]
    public async Task RunsRecordMissingPricesAndFailedRunsCanBeRetried()
    {
        var club = Guid.NewGuid(); var discipline = Guid.NewGuid(); var priced = Guid.NewGuid(); var unpriced = Guid.NewGuid();
        var period = new DateOnly(2027, 3, 1); var tenant = new TenantContext(); tenant.SetDiscipline(club, discipline);
        var ct = TestContext.Current.CancellationToken;
        await using (var db = CreateDb(tenant))
        {
            await BeginScope(db, club, discipline); var now = DateTimeOffset.UtcNow;
            db.Configurations.Add(new DisciplineBillingConfiguration { Id = Guid.NewGuid(), ClubId = club, DisciplineId = discipline,
                GenerationDay = 5, DueDay = 10, TimeZoneId = "America/Argentina/Buenos_Aires", Version = 1, CreatedAt = now, UpdatedAt = now });
            db.CategoryPrices.Add(new CategoryPriceVersion { Id = Guid.NewGuid(), ClubId = club, DisciplineId = discipline,
                CategoryId = priced, Amount = 1000m, Currency = "ARS", EffectiveFrom = period, ChangedBy = "test", CreatedAt = now });
            await db.SaveChangesAsync(ct); await db.Database.CommitTransactionAsync(ct);
        }
        await using (var db = CreateDb(tenant))
        {
            await BeginScope(db, club, discipline);
            var failed = await new FeeGenerationService(db).RecordFailureAsync(club, discipline, period, DateTimeOffset.UtcNow, "TimeoutException", "failure", ct);
            await db.Database.CommitTransactionAsync(ct);
            Assert.Equal(FeeGenerationRunStatus.Failed, failed.Status); Assert.Equal("TimeoutException", failed.ErrorCode);
        }
        await using (var db = CreateDb(tenant))
        {
            await BeginScope(db, club, discipline);
            var retried = await new FeeGenerationService(db).GenerateAsync(club, discipline, period, DateTimeOffset.UtcNow,
                [new BillingEnrollmentSnapshot(Guid.NewGuid(), priced), new BillingEnrollmentSnapshot(Guid.NewGuid(), unpriced)], "retry", ct);
            await db.Database.CommitTransactionAsync(ct);
            Assert.Equal(FeeGenerationRunStatus.CompletedWithErrors, retried.Status);
            Assert.Equal(FeeGenerationService.MissingCategoryPrice, retried.ErrorCode); Assert.Equal(1, retried.GeneratedCount);
        }
        await using (var db = CreateDb(tenant))
        {
            await BeginScope(db, club, discipline);
            Assert.Single(await db.GenerationRuns.ToListAsync(ct)); Assert.Single(await db.Fees.ToListAsync(ct));
            var audit = await db.AuditEvents.Where(x => x.Action == "fees.generated").SingleAsync(ct);
            Assert.Equal("succeeded_with_errors", audit.Result); Assert.Contains("EnrollmentsWithoutPrice", audit.NewValues);
            Assert.Single(await db.AuditEvents.Where(x => x.Action == "fees.generation-failed").ToListAsync(ct));
            await db.Database.CommitTransactionAsync(ct);
        }
    }

    private BillingDbContext CreateDb(TenantContext tenant, bool administrator = false)
    {
        var connection = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString());
        if (!administrator) { connection.Username = "tucuota_app"; connection.Password = "integration-app-only"; }
        return new BillingDbContext(new DbContextOptionsBuilder<BillingDbContext>()
            .UseNpgsql(connection.ConnectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "billing")).Options, tenant);
    }

    private static async Task BeginScope(BillingDbContext db, Guid clubId, Guid disciplineId)
    {
        await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {disciplineId.ToString()}, true)", TestContext.Current.CancellationToken);
    }
}
