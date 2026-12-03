using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Commercial.Domain;
using TuCuota.Modules.Commercial.Persistence;
using TuCuota.Modules.Commercial.Services;

namespace TuCuota.IntegrationTests;

public sealed class CommercialContractTests : IAsyncLifetime
{
    private static readonly CommercialActor Super = new("super-1", "Superadministrator", "session-1", "correlation-1");
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota_r4_commercial").WithUsername("postgres").WithPassword("integration-admin-only").Build();
    private readonly Guid _club = Guid.NewGuid(), _discipline = Guid.NewGuid(), _otherDiscipline = Guid.NewGuid();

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

    private static DateOnly D(int month, int day) => new(2027, month, day);
    private static readonly ContractConditions Base = new(50, PenaltyModes.FixedMonthly, 10000m);

    [Fact]
    [Trait("SPEC", "SPEC-006;SPEC-007")]
    [Trait("AC", "AC-006-06;AC-006-07;AC-006-08;AC-006-10;AC-006-12;AC-006-13;AC-006-14;AC-006-15;AC-007-03;AC-007-04;AC-007-05;AC-007-06;AC-007-07;AC-007-08;AC-007-09;AC-007-10;AC-007-13;AC-007-14;AC-007-15;AC-007-16")]
    public async Task ContractsVersionGraceRenewalsAndAlertsKeepHistory()
    {
        var ct = TestContext.Current.CancellationToken; var today = D(3, 15);
        Guid clubContract = Guid.Empty, disciplineContract = Guid.Empty;
        await InScope(async db =>
        {
            var service = new ContractService(db);
            var a = await service.CreateAsync(_club, null, "Club completo", D(1, 1), D(4, 30), Base, D(3, 1), Super, ct);
            var b = await service.CreateAsync(_club, _discipline, "Disciplina independiente", D(1, 1), null, Base, null, Super, ct);
            Assert.Equal(CommercialOutcome.Succeeded, a.Outcome); Assert.Equal(CommercialOutcome.Succeeded, b.Outcome);
            Assert.Equal(CommercialOutcome.Conflict, (await service.CreateAsync(_club, null, "Duplicado", D(1, 1), null, Base, null, Super, ct)).Outcome);
            clubContract = a.Value!.Id; disciplineContract = b.Value!.Id;
        });

        // AC-006-06/07/08/15: el cambio rige el mes completo y queda auditado con valores anterior y nuevo.
        await InScope(async db =>
        {
            var service = new ContractService(db);
            var current = (await service.VersionForMonthAsync(clubContract, today, ct))!;
            var changed = await service.ChangeConditionsAsync(clubContract, new(80, PenaltyModes.PerMissingPayment, 500m), current.Version, today, Super, ct);
            Assert.Equal(CommercialOutcome.Succeeded, changed.Outcome); Assert.Equal(current.Id, changed.Value!.Id);
            Assert.Equal(CommercialOutcome.StaleVersion, (await service.ChangeConditionsAsync(clubContract, Base, current.Version - 1, today, Super, ct)).Outcome);
            var change = await db.Changes.SingleAsync(x => x.ContractId == clubContract && x.Kind == "contract.conditions-changed", ct);
            Assert.Contains("FixedMonthly", change.PreviousValues); Assert.Contains("PerMissingPayment", change.NewValues); Assert.Equal("super-1", change.ChangedBy);
        });

        // AC-006-10/12/13/14: gracia hasta un mes, extensión, acortamiento sin traslado e independencia.
        await InScope(async db =>
        {
            var service = new ContractService(db);
            var a = await db.Contracts.SingleAsync(x => x.Id == clubContract, ct); var b = await db.Contracts.SingleAsync(x => x.Id == disciplineContract, ct);
            Assert.True(await service.IsGraceExemptAsync(a, D(3, 1), ct)); Assert.False(await service.IsGraceExemptAsync(a, D(4, 1), ct));
            Assert.Equal(CommercialOutcome.Succeeded, (await service.ChangeGraceAsync(clubContract, D(2, 1), a.Version, today, Super, ct)).Outcome);
            Assert.True(await service.IsGraceExemptAsync(a, D(3, 1), ct)); Assert.False(await service.IsGraceExemptAsync(a, D(4, 1), ct));
            Assert.False(await service.IsGraceExemptAsync(b, D(3, 1), ct));
            Assert.Equal(CommercialOutcome.Succeeded, (await service.ChangeGraceAsync(disciplineContract, D(3, 1), b.Version, today, Super, ct)).Outcome);
            Assert.True(await service.IsGraceExemptAsync(b, D(3, 1), ct)); Assert.Equal(D(2, 1), a.GraceEndMonth);
        });

        // AC-007-13/14: alertas a 30 días sin duplicados; con anticipación insuficiente sólo el plazo más corto alcanzado.
        await InScope(async db => Assert.Equal(0, await new CommercialAlertService(db).ProcessAsync(today, ct)));
        await InScope(async db => Assert.Equal(1, await new CommercialAlertService(db).ProcessAsync(D(4, 1), ct)));
        await InScope(async db => Assert.Equal(0, await new CommercialAlertService(db).ProcessAsync(D(4, 1), ct)));
        await InScope(async db =>
        {
            Assert.Equal(1, await new CommercialAlertService(db).ProcessAsync(D(4, 25), ct));
            var thresholds = await db.Alerts.Where(x => x.ContractId == clubContract).Select(x => x.ThresholdDays).OrderBy(x => x).ToListAsync(ct);
            Assert.Equal([7, 30], thresholds);
        });

        // AC-007-03..08: borrador copiado, edición, confirmación futura sin superposición y vigencia por mes completo.
        Guid renewal = Guid.Empty; var renewalDay = D(4, 25);
        await InScope(async db =>
        {
            var service = new ContractService(db);
            var draft = await service.StartRenewalAsync(clubContract, renewalDay, Super, ct);
            Assert.Equal(ContractVersionStatuses.Draft, draft.Value!.Status); Assert.Equal(80, draft.Value.MinimumPayments); Assert.Equal(D(5, 1), draft.Value.StartMonth);
            renewal = draft.Value.Id;
            Assert.Equal(CommercialOutcome.Conflict, (await service.StartRenewalAsync(clubContract, renewalDay, Super, ct)).Outcome);
        });
        await InScope(async db =>
        {
            var service = new ContractService(db);
            var draft = await db.Versions.SingleAsync(x => x.Id == renewal, ct);
            draft = (await service.EditRenewalAsync(renewal, D(5, 1), D(12, 31), new(100, PenaltyModes.FixedMonthly, 20000m), draft.Version, renewalDay, Super, ct)).Value!;
            var tooEarly = (await service.EditRenewalAsync(renewal, D(4, 1), D(12, 31), Base, draft.Version, renewalDay, Super, ct)).Value!;
            Assert.Equal(CommercialOutcome.Conflict, (await service.ConfirmRenewalAsync(renewal, tooEarly.Version, renewalDay, Super, ct)).Outcome);
            draft = (await service.EditRenewalAsync(renewal, D(5, 1), D(12, 31), new(100, PenaltyModes.FixedMonthly, 20000m), tooEarly.Version, renewalDay, Super, ct)).Value!;
            var confirmed = await service.ConfirmRenewalAsync(renewal, draft.Version, renewalDay, Super, ct);
            Assert.Equal(CommercialOutcome.Succeeded, confirmed.Outcome);
            var edited = await service.EditRenewalAsync(renewal, D(5, 1), D(12, 31), new(120, PenaltyModes.FixedMonthly, 20000m), confirmed.Value!.Version, renewalDay, Super, ct);
            Assert.Equal(CommercialOutcome.Succeeded, edited.Outcome);
            Assert.Equal(80, (await service.VersionForMonthAsync(clubContract, D(4, 1), ct))!.MinimumPayments);
            Assert.Equal(120, (await service.VersionForMonthAsync(clubContract, D(5, 1), ct))!.MinimumPayments);
            Assert.Null(await service.ExpiryDateAsync(await db.Contracts.SingleAsync(x => x.Id == clubContract, ct), renewalDay, ct));
            Assert.Equal(CommercialOutcome.NotAllowed, (await service.EditRenewalAsync(renewal, D(5, 1), D(12, 31), Base, edited.Value!.Version, D(5, 2), Super, ct)).Outcome);
        });

        // AC-007-15/16: renovar resuelve las alertas activas sin borrarlas.
        await InScope(async db =>
        {
            await new CommercialAlertService(db).ProcessAsync(renewalDay, ct);
            Assert.Empty(await db.Alerts.Where(x => x.ContractId == clubContract && x.ResolvedAt == null).ToListAsync(ct));
            Assert.Equal(2, await db.Alerts.CountAsync(x => x.ContractId == clubContract, ct));
        });

        // AC-007-09/10: cancelación programada con justificación; una versión vigente no se cancela.
        await InScope(async db =>
        {
            var service = new ContractService(db);
            var draft = (await service.StartRenewalAsync(disciplineContract, today, Super, ct)).Value!;
            var confirmed = (await service.ConfirmRenewalAsync(draft.Id, draft.Version, today, Super, ct)).Value!;
            Assert.Equal(CommercialOutcome.Invalid, (await service.CancelRenewalAsync(confirmed.Id, " ", confirmed.Version, today, Super, ct)).Outcome);
            var cancelled = await service.CancelRenewalAsync(confirmed.Id, "Se renegocia en otro momento", confirmed.Version, today, Super, ct);
            Assert.Equal(ContractVersionStatuses.Cancelled, cancelled.Value!.Status);
            Assert.Equal(1, (await service.VersionForMonthAsync(disciplineContract, D(6, 1), ct))!.Number);
            var vigente = (await service.VersionForMonthAsync(disciplineContract, today, ct))!;
            Assert.Equal(CommercialOutcome.NotAllowed, (await service.CancelRenewalAsync(vigente.Id, "No corresponde", vigente.Version, today, Super, ct)).Outcome);
        });

        // Historial inmutable y aislamiento por club.
        await InScope(async db => await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("DELETE FROM commercial.contract_changes", ct)));
        var other = Guid.NewGuid();
        await using (var db = CreateDb(TenantContext.ForClub(other)))
        {
            await BeginScope(db, other);
            Assert.Empty(await db.Contracts.IgnoreQueryFilters().ToListAsync(ct)); Assert.Empty(await db.Alerts.IgnoreQueryFilters().ToListAsync(ct));
            await db.Database.CommitTransactionAsync(ct);
        }
    }

    [Fact]
    [Trait("SPEC", "SPEC-007")]
    [Trait("AC", "AC-007-01;AC-007-02;AC-007-11;AC-007-12;AC-007-15")]
    public async Task ExpiredContractKeepsConditionsAndContinuityIsAlertedWithoutSuspension()
    {
        var ct = TestContext.Current.CancellationToken; var today = D(3, 15); Guid contract = Guid.Empty;
        await InScope(async db => contract = (await new ContractService(db).CreateAsync(_club, _otherDiscipline, "Vencida", D(1, 1), D(3, 10), Base, null, Super, ct)).Value!.Id);
        await InScope(async db =>
        {
            Assert.Equal(1, await new CommercialAlertService(db).ProcessAsync(today, ct));
            var alert = await db.Alerts.SingleAsync(x => x.ContractId == contract, ct);
            Assert.Equal((CommercialAlertKinds.ContractExpiry, 0, D(3, 10)), (alert.Kind, alert.ThresholdDays, alert.TargetDate));
            Assert.Equal(50, (await new ContractService(db).VersionForMonthAsync(contract, D(4, 1), ct))!.MinimumPayments);
        });
        await InScope(async db =>
        {
            var service = new ContractService(db); var c = await db.Contracts.SingleAsync(x => x.Id == contract, ct);
            Assert.Equal(CommercialOutcome.Invalid, (await service.AuthorizeContinuityAsync(contract, today, c.Version, today, Super, ct)).Outcome);
            Assert.Equal(CommercialOutcome.Succeeded, (await service.AuthorizeContinuityAsync(contract, D(4, 10), c.Version, today, Super, ct)).Outcome);
        });
        await InScope(async db =>
        {
            Assert.Equal(1, await new CommercialAlertService(db).ProcessAsync(today, ct));
            var active = await db.Alerts.SingleAsync(x => x.ContractId == contract && x.ResolvedAt == null, ct);
            Assert.Equal((CommercialAlertKinds.ContinuityExpiry, 30), (active.Kind, active.ThresholdDays));
            Assert.Equal(1, await new CommercialAlertService(db).ProcessAsync(D(4, 11), ct));
            Assert.Equal([0, 30], await db.Alerts.Where(x => x.ContractId == contract && x.ResolvedAt == null).Select(x => x.ThresholdDays).OrderBy(x => x).ToListAsync(ct));
            Assert.Equal(50, (await new ContractService(db).VersionForMonthAsync(contract, D(5, 1), ct))!.MinimumPayments);
            Assert.Contains(await db.Changes.Select(x => x.Kind).ToListAsync(ct), x => x == "contract.continuity-authorized");
        });
    }

    private async Task InScope(Func<CommercialDbContext, Task> action)
    {
        await using var db = CreateDb(TenantContext.ForClub(_club));
        await BeginScope(db, _club);
        await action(db);
        await db.Database.CommitTransactionAsync(TestContext.Current.CancellationToken);
    }

    private CommercialDbContext CreateDb(TenantContext tenant, bool administrator = false)
    {
        var connection = new NpgsqlConnectionStringBuilder(_postgres.GetConnectionString());
        if (!administrator) { connection.Username = "tucuota_app"; connection.Password = "integration-app-only"; }
        return new CommercialDbContext(new DbContextOptionsBuilder<CommercialDbContext>()
            .UseNpgsql(connection.ConnectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "commercial")).Options, tenant);
    }

    private static async Task BeginScope(CommercialDbContext db, Guid clubId)
    {
        await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", TestContext.Current.CancellationToken);
    }
}
