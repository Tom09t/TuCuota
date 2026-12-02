using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Commercial.Domain;
using TuCuota.Modules.Commercial.Persistence;
using TuCuota.Modules.Commercial.Services;

namespace TuCuota.IntegrationTests;

public sealed class CommercialSettlementTests : IAsyncLifetime
{
    private static readonly CommercialActor Super = new("super-1", "Superadministrator", "session-1", "correlation-1");
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota_r4_settlements").WithUsername("postgres").WithPassword("integration-admin-only").Build();
    private readonly Guid _club = Guid.NewGuid(), _clubDiscipline = Guid.NewGuid(), _independent = Guid.NewGuid(), _graceDiscipline = Guid.NewGuid();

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
    private static DateTimeOffset At(int month, int day, int hour = 15) => new(2027, month, day, hour, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("SPEC", "SPEC-005;SPEC-006")]
    [Trait("AC", "AC-005-03;AC-005-04;AC-005-05;AC-005-06;AC-005-07;AC-005-09;AC-005-10;AC-005-11;AC-005-12;AC-005-13;AC-005-14;AC-005-16;AC-006-01;AC-006-02;AC-006-03;AC-006-04;AC-006-06;AC-006-09;AC-006-10;AC-006-11")]
    public async Task CountingClosingAndSettlementReviewFollowTheContract()
    {
        var ct = TestContext.Current.CancellationToken;
        Guid clubContract = Guid.Empty, independent = Guid.Empty, graceContract = Guid.Empty;
        await InScope(async db =>
        {
            var service = new ContractService(db);
            clubContract = (await service.CreateAsync(_club, null, "Club", D(1, 1), null, new(5, PenaltyModes.FixedMonthly, 5000m), null, Super, ct)).Value!.Id;
            independent = (await service.CreateAsync(_club, _independent, "Independiente", D(1, 1), null, new(1, PenaltyModes.PerMissingPayment, 1000m), null, Super, ct)).Value!.Id;
            graceContract = (await service.CreateAsync(_club, _graceDiscipline, "Con gracia", D(1, 1), null, new(10, PenaltyModes.FixedMonthly, 9000m), D(3, 1), Super, ct)).Value!.Id;
        });

        // AC-005-06/07/09: cada cuota cuenta una vez en el mes de confirmación (hora de Buenos Aires), aunque sea de un período anterior o de un checkout agrupado.
        await InScope(async db =>
        {
            var service = new SettlementService(db);
            Assert.True(await service.RecordGatewayPaymentAsync(_club, _clubDiscipline, Guid.NewGuid(), "op-1", At(3, 5), ct));
            var grouped = Guid.NewGuid();
            Assert.True(await service.RecordGatewayPaymentAsync(_club, _clubDiscipline, grouped, "op-2", At(3, 6), ct));
            Assert.True(await service.RecordGatewayPaymentAsync(_club, _clubDiscipline, Guid.NewGuid(), "op-2", At(3, 6), ct));
            Assert.False(await service.RecordGatewayPaymentAsync(_club, _clubDiscipline, grouped, "op-2", At(3, 7), ct));
            Assert.True(await service.RecordGatewayPaymentAsync(_club, _clubDiscipline, Guid.NewGuid(), "op-3", new DateTimeOffset(2027, 4, 1, 2, 0, 0, TimeSpan.Zero), ct));
            Assert.True(await service.RecordGatewayPaymentAsync(_club, _independent, Guid.NewGuid(), "op-4", At(3, 9), ct));
            Assert.True(await service.RecordGatewayPaymentAsync(_club, _graceDiscipline, Guid.NewGuid(), "op-5", At(3, 9), ct));
            Assert.Equal(4, await db.CountedPayments.CountAsync(x => x.ContractId == clubContract && x.Month == D(3, 1), ct));
        });

        // AC-006-06: el nuevo mínimo rige para el mes completo en curso.
        await InScope(async db =>
        {
            var service = new ContractService(db); var version = (await service.VersionForMonthAsync(clubContract, D(3, 20), ct))!;
            Assert.Equal(CommercialOutcome.Succeeded, (await service.ChangeConditionsAsync(clubContract, new(6, PenaltyModes.FixedMonthly, 5000m), version.Version, D(3, 20), Super, ct)).Outcome);
        });

        // AC-005-03/04/05/10 y AC-006-10/11: cierre con cargo fijo, mínimo alcanzado y gracia, una sola vez.
        await InScope(async db =>
        {
            var service = new SettlementService(db);
            Assert.Equal(3, await service.CloseDueMonthsAsync(D(4, 1), ct));
            Assert.Equal(0, await service.CloseDueMonthsAsync(D(4, 2), ct));
            var club = await db.Closures.SingleAsync(x => x.ContractId == clubContract, ct);
            Assert.Equal((4, 6, 5000m), (club.CountedPayments, club.MinimumPayments, club.Charge));
            var settlement = await db.Settlements.SingleAsync(x => x.ContractId == clubContract, ct);
            Assert.Equal((SettlementStatuses.PendingApproval, 5000m), (settlement.Status, settlement.OriginalAmount));
            Assert.Equal(0m, (await db.Closures.SingleAsync(x => x.ContractId == independent, ct)).Charge);
            var grace = await db.Closures.SingleAsync(x => x.ContractId == graceContract, ct);
            Assert.True(grace.GraceExempt); Assert.Equal(1, grace.CountedPayments); Assert.Equal(0m, grace.Charge);
            Assert.Equal(1, await db.Settlements.CountAsync(ct));
        });

        // AC-006-09: un cambio posterior no recalcula la liquidación cerrada.
        await InScope(async db =>
        {
            var service = new ContractService(db); var version = (await service.VersionForMonthAsync(clubContract, D(4, 2), ct))!;
            await service.ChangeConditionsAsync(clubContract, new(1, PenaltyModes.FixedMonthly, 1m), version.Version, D(4, 2), Super, ct);
            Assert.Equal(5000m, (await db.Settlements.SingleAsync(x => x.ContractId == clubContract, ct)).OriginalAmount);
            await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE commercial.settlements SET \"OriginalAmount\" = 1", ct));
        });

        // Abril: la disciplina independiente queda sin pagos → cargo por faltante; mayo se condona.
        await InScope(async db =>
        {
            var service = new SettlementService(db);
            await service.CloseDueMonthsAsync(D(5, 1), ct); await service.CloseDueMonthsAsync(D(6, 1), ct);
            Assert.Equal(1000m, (await db.Settlements.SingleAsync(x => x.ContractId == independent && x.Month == D(4, 1), ct)).OriginalAmount);
        });

        var today = D(6, 2);
        await InScope(async db =>
        {
            var service = new SettlementService(db);
            var club = await db.Settlements.SingleAsync(x => x.ContractId == clubContract && x.Month == D(3, 1), ct);
            var april = await db.Settlements.SingleAsync(x => x.ContractId == independent && x.Month == D(4, 1), ct);
            var may = await db.Settlements.SingleAsync(x => x.ContractId == independent && x.Month == D(5, 1), ct);
            // AC-005-11: antes de aprobar no puede cobrarse.
            Assert.Equal(CommercialOutcome.NotAllowed, (await service.RecordExternalPaymentAsync(club.Id, "Transferencia", today, club.Version, today, Super, ct)).Outcome);
            // AC-006-01: aprobación sin ajuste.
            var approved = (await service.DecideAsync(club.Id, SettlementDecisions.Approved, null, null, club.Version, today, Super, ct)).Value!;
            Assert.Equal((SettlementStatuses.Pending, 5000m, (DateOnly?)D(6, 12)), (approved.Status, approved.FinalAmount, approved.DueDate));
            // AC-006-04 y AC-006-02: el ajuste exige justificación y conserva el original.
            Assert.Equal(CommercialOutcome.Invalid, (await service.DecideAsync(april.Id, SettlementDecisions.Adjusted, 500m, " ", april.Version, today, Super, ct)).Outcome);
            var adjusted = (await service.DecideAsync(april.Id, SettlementDecisions.Adjusted, 500m, "Acuerdo comercial", april.Version, today, Super, ct)).Value!;
            Assert.Equal((1000m, 500m, "super-1"), (adjusted.OriginalAmount, adjusted.FinalAmount!.Value, adjusted.DecidedBy!));
            // AC-006-03: condonación total.
            var forgiven = (await service.DecideAsync(may.Id, SettlementDecisions.Forgiven, null, "Inicio de temporada", may.Version, today, Super, ct)).Value!;
            Assert.Equal((SettlementStatuses.Forgiven, 0m), (forgiven.Status, forgiven.FinalAmount!.Value));
            // AC-005-12: pago externo con medio, fecha y responsable.
            var paid = (await service.RecordExternalPaymentAsync(club.Id, "Transferencia", today, approved.Version, today, Super, ct)).Value!;
            Assert.Equal((SettlementStatuses.Paid, "Transferencia", "super-1"), (paid.Status, paid.PaymentMethod!, paid.PaymentRecordedBy!));
        });

        // AC-005-13: vencida al día siguiente del vencimiento, con alerta y sin suspensión.
        await InScope(async db =>
        {
            var service = new SettlementService(db);
            Assert.Equal(0, await service.ProcessOverdueAsync(D(6, 12), ct));
            Assert.Equal(1, await service.ProcessOverdueAsync(D(6, 13), ct));
            Assert.Equal(SettlementStatuses.Overdue, (await db.Settlements.SingleAsync(x => x.ContractId == independent && x.Month == D(4, 1), ct)).Status);
            Assert.Single(await db.Alerts.Where(x => x.Kind == SettlementService.SettlementOverdueAlert && x.ResolvedAt == null).ToListAsync(ct));
            Assert.False(await service.IsSuspendedAsync(_independent, ct));
        });

        // AC-005-14: la suspensión de un responsable independiente no afecta a las demás disciplinas del club.
        await InScope(async db =>
        {
            var service = new SettlementService(db);
            Assert.Equal(CommercialOutcome.Invalid, (await service.SuspendAsync(independent, "", D(6, 14), Super, ct)).Outcome);
            Assert.Equal(CommercialOutcome.Succeeded, (await service.SuspendAsync(independent, "Deuda vencida", D(6, 14), Super, ct)).Outcome);
            Assert.True(await service.IsSuspendedAsync(_independent, ct));
            Assert.False(await service.IsSuspendedAsync(_clubDiscipline, ct)); Assert.False(await service.IsSuspendedAsync(_graceDiscipline, ct));
            var reactivated = (await service.ReactivateAsync(independent, true, D(9, 3), Super, ct)).Value!;
            Assert.Equal([D(6, 1), D(7, 1), D(8, 1)], SettlementService.RegularizableMonths(reactivated));
            Assert.Equal(3, (await service.RegularizationMonthsAsync(_independent, ct)).Count);
            Assert.Empty(await service.RegularizationMonthsAsync(_clubDiscipline, ct));

            // AC-005-16: reactivar sin regularización restablece la operación y deja esos meses sin cuotas nuevas.
            Assert.Equal(CommercialOutcome.Succeeded, (await service.SuspendAsync(independent, "Nueva deuda vencida", D(10, 5), Super, ct)).Outcome);
            var withoutRegularization = (await service.ReactivateAsync(independent, false, D(12, 2), Super, ct)).Value!;
            Assert.False(await service.IsSuspendedAsync(_independent, ct));
            Assert.Equal(3, (await service.RegularizationMonthsAsync(_independent, ct)).Count);
            Assert.DoesNotContain(D(10, 1), await service.RegularizationMonthsAsync(_independent, ct));
            Assert.False(withoutRegularization.RegularizationEnabled);
        });
    }

    private async Task InScope(Func<CommercialDbContext, Task> action)
    {
        await using var db = CreateDb(TenantContext.ForClub(_club));
        await db.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {_club.ToString()}, true)", TestContext.Current.CancellationToken);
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
}
