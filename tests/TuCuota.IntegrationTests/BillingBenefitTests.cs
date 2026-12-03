using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Billing.Services;

namespace TuCuota.IntegrationTests;

public sealed class BillingBenefitTests : IAsyncLifetime
{
    private static readonly BillingActor Admin = new("admin-1", "DisciplineAdministrator", "session-1", "correlation-1");
    private static readonly DateOnly February = new(2027, 2, 1), March = new(2027, 3, 1), April = new(2027, 4, 1);
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota_r4_benefits").WithUsername("postgres").WithPassword("integration-admin-only").Build();
    private readonly Guid _club = Guid.NewGuid(), _discipline = Guid.NewGuid(), _category = Guid.NewGuid();
    private readonly Guid _e1 = Guid.NewGuid(), _e2 = Guid.NewGuid(), _e3 = Guid.NewGuid();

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
    [Trait("AC", "AC-003-02;AC-003-03;AC-003-04;AC-003-05;AC-003-06;AC-003-07;AC-003-08;AC-003-09;AC-003-15;AC-003-16;AC-003-17")]
    public async Task BenefitsAndLateChargesKeepHistoricalEvidence()
    {
        var ct = TestContext.Current.CancellationToken;
        var today = new DateOnly(2027, 3, 15);
        await InScope(async db =>
        {
            var now = DateTimeOffset.UtcNow;
            db.Configurations.Add(new DisciplineBillingConfiguration { Id = Guid.NewGuid(), ClubId = _club, DisciplineId = _discipline,
                GenerationDay = 1, DueDay = 10, TimeZoneId = "America/Argentina/Buenos_Aires", Version = 1, CreatedAt = now, UpdatedAt = now });
            db.CategoryPrices.Add(new CategoryPriceVersion { Id = Guid.NewGuid(), ClubId = _club, DisciplineId = _discipline, CategoryId = _category,
                Amount = 10000m, Currency = "ARS", EffectiveFrom = new DateOnly(2027, 1, 1), ChangedBy = "test", CreatedAt = now });
            await db.SaveChangesAsync(ct);
            var policy = await new LateChargePolicyService(db).ChangeAsync(_club, _discipline,
                new LateChargePolicyRequest(true, 0, LateChargeModes.Percentage, null, 10m, null, 0), Admin, ct);
            Assert.Equal(BenefitOutcome.Succeeded, policy.Outcome);
        });
        await Generate(February); await Generate(March);

        // AC-003-04 y AC-003-17: aplicar al mes actual recalcula el pendiente y el recargo porcentual sobre el nuevo importe.
        Guid e1Benefit = Guid.Empty;
        await InScope(async db =>
        {
            var result = await new BenefitService(db).AssignAsync(_club, _discipline,
                new BenefitRequest(_e1, BenefitKinds.Percentage, 50m, null, March, null), today, Admin, ct);
            Assert.Equal(BenefitOutcome.Succeeded, result.Outcome); e1Benefit = result.Benefit!.Id;
            var adjustment = Assert.IsType<FeeAmountAdjustment>(result.Adjustment);
            Assert.Equal(10000m, adjustment.PreviousAmount); Assert.Equal(5000m, adjustment.NewAmount);
            Assert.Equal(1000m, adjustment.PreviousLateCharge); Assert.Equal(500m, adjustment.NewLateCharge);
            Assert.Equal("admin-1", adjustment.ChangedBy);
        });
        await InScope(async db =>
        {
            var march = await db.Fees.SingleAsync(x => x.EnrollmentId == _e1 && x.Period == March, ct);
            Assert.Equal(5000m, march.Amount); Assert.Equal(10000m, march.BaseAmount); Assert.Equal(new DateOnly(2027, 3, 10), march.DueDate);
            Assert.Equal(500m, LateChargeCalculator.Calculate(march.DueDate, march.Amount, LateChargePolicySnapshot.From(march), today).LateCharge);
            // AC-003-06: el mes anterior no cambia.
            Assert.Equal(10000m, (await db.Fees.SingleAsync(x => x.EnrollmentId == _e1 && x.Period == February, ct)).Amount);
            Assert.Contains(await db.AuditEvents.Select(x => x.Action).ToListAsync(ct), x => x == "fee.recalculated");
        });

        // AC-003-05: desde el mes siguiente la cuota existente conserva su importe.
        await InScope(async db =>
        {
            var result = await new BenefitService(db).AssignAsync(_club, _discipline,
                new BenefitRequest(_e2, BenefitKinds.FixedAmount, 3000m, null, April, null), today, Admin, ct);
            Assert.Equal(BenefitOutcome.Succeeded, result.Outcome); Assert.Null(result.Adjustment);
            Assert.Equal(10000m, (await db.Fees.SingleAsync(x => x.EnrollmentId == _e2 && x.Period == March, ct)).Amount);
            // Un beneficio no puede comenzar en un mes anterior.
            Assert.Equal(BenefitOutcome.Invalid, (await new BenefitService(db).AssignAsync(_club, _discipline,
                new BenefitRequest(_e3, BenefitKinds.Percentage, 5m, null, February, null), today, Admin, ct)).Outcome);
        });

        // AC-003-03 y AC-003-07: sin acumulación; el reemplazo exige confirmación y conserva historial sin superposición.
        await InScope(async db =>
        {
            var service = new BenefitService(db);
            var overlap = await service.AssignAsync(_club, _discipline, new BenefitRequest(_e1, BenefitKinds.FixedAmount, 2000m, null, April, null), today, Admin, ct);
            Assert.Equal(BenefitOutcome.Overlap, overlap.Outcome); Assert.Equal(e1Benefit, overlap.Conflicting!.Id);
            var unconfirmed = await service.ReplaceAsync(_club, _discipline, e1Benefit,
                new BenefitRequest(_e1, BenefitKinds.FixedAmount, 2000m, null, April, null), false, 1, today, Admin, ct);
            Assert.Equal(BenefitOutcome.ConfirmationRequired, unconfirmed.Outcome);
        });
        await InScope(async db =>
        {
            var replaced = await new BenefitService(db).ReplaceAsync(_club, _discipline, e1Benefit,
                new BenefitRequest(_e1, BenefitKinds.FixedAmount, 2000m, null, April, null), true, 1, today, Admin, ct);
            Assert.Equal(BenefitOutcome.Succeeded, replaced.Outcome); Assert.Null(replaced.Adjustment);
            Assert.Equal(March, replaced.Conflicting!.EndPeriod); Assert.Equal(replaced.Benefit!.Id, replaced.Conflicting.ReplacedByBenefitId);
        });

        // AC-003-08: cambios de beca con alcance elegido y versiones históricas.
        Guid typeId = Guid.Empty;
        await InScope(async db =>
        {
            var service = new BenefitService(db);
            var created = await service.CreateScholarshipTypeAsync(_club, _discipline, "Hermanos", ScholarshipRuleKinds.Percentage, 30m, Admin, ct);
            typeId = created.Type!.Id;
            Assert.Equal(BenefitOutcome.Succeeded, (await service.AssignAsync(_club, _discipline,
                new BenefitRequest(_e3, BenefitKinds.Scholarship, null, typeId, April, null), today, Admin, ct)).Outcome);
            var current = await service.ChangeScholarshipRulesAsync(typeId, ScholarshipRuleKinds.Percentage, 40m, ScholarshipChangeScopes.CurrentBeneficiaries, 1, Admin, ct);
            Assert.Equal(1, current.UpdatedBeneficiaries);
            var newOnly = await service.ChangeScholarshipRulesAsync(typeId, ScholarshipRuleKinds.Percentage, 60m, ScholarshipChangeScopes.NewAssignmentsOnly, 2, Admin, ct);
            Assert.Equal(0, newOnly.UpdatedBeneficiaries);
            Assert.Equal(3, await db.ScholarshipRules.CountAsync(x => x.ScholarshipTypeId == typeId, ct));
            Assert.Equal(BenefitOutcome.InUse, (await service.SetScholarshipTypeStatusAsync(typeId, false, 3, today, Admin, ct)).Outcome);
        });

        // AC-003-16: la política nueva sólo rige para cuotas nuevas.
        await InScope(async db => Assert.Equal(BenefitOutcome.Succeeded, (await new LateChargePolicyService(db).ChangeAsync(_club, _discipline,
            new LateChargePolicyRequest(true, 5, LateChargeModes.Progressive, null, null, [new(1, 5m), new(11, 10m)], 1), Admin, ct)).Outcome));
        await Generate(April);

        await InScope(async db =>
        {
            var fees = await db.Fees.Where(x => x.Period == April).ToDictionaryAsync(x => x.EnrollmentId, ct);
            Assert.Equal(2000m, fees[_e1].Amount); Assert.Equal(3000m, fees[_e2].Amount); Assert.Equal(6000m, fees[_e3].Amount);
            Assert.All(fees.Values, fee => { Assert.Equal(LateChargeModes.Progressive, fee.LateChargeMode); Assert.Equal(5, fee.LateChargeGraceDays); });
            var march = await db.Fees.Where(x => x.Period == March).ToListAsync(ct);
            Assert.All(march, fee => { Assert.Equal(LateChargeModes.Percentage, fee.LateChargeMode); Assert.Equal(10m, fee.LateChargePercentage); });
            Assert.NotNull(fees[_e3].ScholarshipRuleVersionId); Assert.Equal(40m, fees[_e3].BenefitValue);
        });

        // Historial inmutable y aislamiento entre clubes.
        await InScope(async db =>
        {
            await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE billing.late_charge_policy_versions SET \"GraceDays\" = 9", ct));
        });
        var other = new TenantContext(); var otherClub = Guid.NewGuid(); var otherDiscipline = Guid.NewGuid(); other.SetDiscipline(otherClub, otherDiscipline);
        await using (var db = CreateDb(other))
        {
            await BeginScope(db, otherClub, otherDiscipline);
            Assert.Empty(await db.Benefits.IgnoreQueryFilters().ToListAsync(ct));
            Assert.Empty(await db.FeeAdjustments.IgnoreQueryFilters().ToListAsync(ct));
            Assert.Empty(await db.ScholarshipTypes.IgnoreQueryFilters().ToListAsync(ct));
            Assert.Empty(await db.LateChargePolicies.IgnoreQueryFilters().ToListAsync(ct));
            await db.Database.CommitTransactionAsync(ct);
        }
    }

    private async Task Generate(DateOnly period) => await InScope(async db =>
        await new FeeGenerationService(db).GenerateAsync(_club, _discipline, period, DateTimeOffset.UtcNow,
            [new BillingEnrollmentSnapshot(_e1, _category), new BillingEnrollmentSnapshot(_e2, _category), new BillingEnrollmentSnapshot(_e3, _category)],
            "test", TestContext.Current.CancellationToken));

    private async Task InScope(Func<BillingDbContext, Task> action)
    {
        var tenant = new TenantContext(); tenant.SetDiscipline(_club, _discipline);
        await using var db = CreateDb(tenant);
        await BeginScope(db, _club, _discipline);
        await action(db);
        await db.Database.CommitTransactionAsync(TestContext.Current.CancellationToken);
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
