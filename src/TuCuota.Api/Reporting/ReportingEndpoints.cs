using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Billing.Services;
using TuCuota.Modules.Payments.Persistence;
using TuCuota.Modules.Reconciliation.Domain;
using TuCuota.Modules.Reconciliation.Persistence;
using TuCuota.Modules.Reporting.Dashboards;
using TuCuota.Modules.Sports.Persistence;

namespace TuCuota.Api.Reporting;

/// <summary>R5.4 — Lectura financiera básica por disciplina y consolidado del delegado (SPEC-008).</summary>
public static class ReportingEndpoints
{
    private const int MaxMonths = 24;

    public static void MapReportingEndpoints(this WebApplication app)
    {
        app.MapGroup("/api/reporting").RequireAuthorization("ClubAdministrator")
            .MapGet("/dashboard", GetDashboard).WithName("GetFinancialDashboard")
            .Produces<FinancialDashboardResponse>().Produces(400).Produces(403);
    }

    private static async Task<IResult> GetDashboard(DateOnly? from, DateOnly? to, Guid? categoryId, Guid? disciplineId,
        AccessDbContext access, SportsDbContext sports, BillingDbContext billing, PaymentsDbContext payments, ReconciliationDbContext reconciliation, TenantContext tenant,
        BillingClock clock, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Results.Forbid();
        // AC-008-06: un administrador sólo consulta su disciplina; el delegado puede acotar a una disciplina de su club.
        if (disciplineId is not null && tenant.DisciplineId is not null && disciplineId != tenant.DisciplineId) return Results.Forbid();

        var asOf = clock.Today();
        var end = DisciplineDashboardCalculator.MonthStart(to ?? asOf);
        var start = DisciplineDashboardCalculator.MonthStart(from ?? end.AddMonths(-5));
        var months = (end.Year - start.Year) * 12 + end.Month - start.Month + 1;
        if (months < 1 || months > MaxMonths)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["range"] = [$"El rango debe abarcar entre 1 y {MaxMonths} meses."] });

        // Las disciplinas visibles se leen con Access, cuyo contexto ya usa la autenticación del request.
        // No se usa TenantDatabaseScope: reiniciaría el ámbito de disciplina del TenantContext.
        if (access.Database.CurrentTransaction is null) await access.Database.BeginTransactionAsync(ct);
        await access.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {tenant.ClubId.ToString()}, true)", ct);
        var disciplines = await access.Disciplines.AsNoTracking()
            .Where(x => tenant.DisciplineId == null || x.Id == tenant.DisciplineId)
            .Where(x => disciplineId == null || x.Id == disciplineId)
            .OrderBy(x => x.Name).Select(x => new { x.Id, x.Name }).ToListAsync(ct);
        await access.Database.CommitTransactionAsync(ct);
        if (disciplineId is not null && disciplines.Count == 0) return Results.Forbid();

        // Una sola instantánea consistente para todos los módulos leídos (REPEATABLE READ, sin escrituras).
        var connection = billing.Database.GetDbConnection();
        await billing.Database.OpenConnectionAsync(ct);
        try
        {
            await using var transaction = await billing.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            foreach (var db in new DbContext[] { sports, payments, reconciliation })
            {
                db.Database.SetDbConnection(connection);
                await db.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);
            }
            await billing.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {tenant.ClubId.ToString()}, true)", ct);
            var scopeDiscipline = tenant.DisciplineId?.ToString() ?? string.Empty;
            await billing.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {scopeDiscipline}, true)", ct);

            var ids = disciplines.Select(x => x.Id).ToArray();

            var lastDay = end.AddMonths(1).AddDays(-1);
            var fees = await billing.Fees.AsNoTracking().Where(x => ids.Contains(x.DisciplineId) && x.Period >= start && x.Period <= end).ToListAsync(ct);
            var paymentRows = await payments.Payments.AsNoTracking()
                .Where(x => ids.Contains(x.DisciplineId) && x.PaidOn >= start && x.PaidOn <= lastDay)
                // D4: un pago revertido deja de contar como recaudación; su historia se conserva en Payments.
                .Where(x => !payments.Reversals.Any(r => r.PaymentId == x.Id))
                .Select(x => new { x.Id, x.Origin, x.PaidOn }).ToListAsync(ct);
            var paymentIds = paymentRows.Select(x => x.Id).ToArray();
            var allocations = await payments.Allocations.AsNoTracking().Where(x => paymentIds.Contains(x.PaymentId)).ToListAsync(ct);
            var allocatedFeeIds = allocations.Select(x => x.FeeId).Distinct().ToArray();
            var allocatedCategories = await billing.Fees.AsNoTracking().Where(x => allocatedFeeIds.Contains(x.Id))
                .Select(x => new { x.Id, x.CategoryId }).ToDictionaryAsync(x => x.Id, x => x.CategoryId, ct);
            var players = await sports.Enrollments.AsNoTracking().Where(x => ids.Contains(x.DisciplineId) && x.IsActive)
                .Select(x => new ActivePlayerFact(x.Id, x.DisciplineId, x.CategoryId)).ToListAsync(ct);
            // R6.7: liquidación conciliada de los cobros online (aprobado vs. liquidado, comisión y costo de pasarela).
            var onlineIds = paymentRows.Where(x => x.Origin == DisciplineDashboardCalculator.GatewayOrigin).Select(x => x.Id).ToArray();
            var checkouts = await payments.Checkouts.AsNoTracking().Where(x => x.PaymentId != null && onlineIds.Contains(x.PaymentId!.Value))
                .Select(x => new { PaymentId = x.PaymentId!.Value, x.DisciplineId, x.Total, x.ServiceCharge }).ToListAsync(ct);
            var settlements = await reconciliation.Settlements.AsNoTracking().Where(x => onlineIds.Contains(x.PaymentId))
                .ToDictionaryAsync(x => x.PaymentId, ct);
            await transaction.RollbackAsync(ct);
            var onlineFacts = checkouts.Select(x =>
            {
                var settlement = settlements.GetValueOrDefault(x.PaymentId);
                return new OnlineSettlementFact(x.PaymentId, x.DisciplineId, x.Total, x.ServiceCharge, settlement?.Status == SettlementStatuses.Settled,
                    settlement?.GatewayFee, settlement?.NetAmount);
            });

            var feeFacts = fees.Select(fee => new FeeFact(fee.Id, fee.DisciplineId, fee.CategoryId, fee.Period, fee.DueDate, fee.BaseAmount, fee.Amount,
                fee.Status == FeeStatuses.Paid,
                fee.Status == FeeStatuses.Paid ? fee.Amount : LateChargeCalculator.Calculate(fee.DueDate, fee.Amount, LateChargePolicySnapshot.From(fee), asOf).TotalDue));
            var byPayment = paymentRows.ToDictionary(x => x.Id);
            var collectionFacts = allocations.Select(a => new CollectionFact(a.PaymentId, a.FeeId, a.DisciplineId,
                allocatedCategories.GetValueOrDefault(a.FeeId), byPayment[a.PaymentId].Origin, byPayment[a.PaymentId].PaidOn, a.FeeAmount, a.LateCharge, a.Amount));

            var result = DisciplineDashboardCalculator.Calculate(new DashboardFilter(start, end, categoryId, asOf), ids, feeFacts, collectionFacts, players, onlineFacts);
            var names = disciplines.ToDictionary(x => x.Id, x => x.Name);
            return Results.Ok(new FinancialDashboardResponse(start, end, categoryId, asOf, clock.GetUtcNow(), "ARS", ToResponse(result.Totals),
                result.Evolution.Select(ToResponse).ToList(),
                result.Disciplines.Select(d => new DisciplineDashboardResponse(d.DisciplineId, names[d.DisciplineId], ToResponse(d.Totals),
                    d.Evolution.Select(ToResponse).ToList())).ToList()));
        }
        finally
        {
            await billing.Database.CloseConnectionAsync();
        }
    }

    private static DashboardTotalsResponse ToResponse(DashboardTotals x) => new(x.ActivePlayers, x.FeesIssued, x.NominalBaseAmount, x.NominalAmount,
        x.FeesPaid, x.FeesPending, x.FeesOverdue, x.PendingNotDue, x.OverdueAmount, x.OverdueLateCharges, x.OverdueTotal, x.Payments,
        x.CollectedExternal, x.CollectedExternalLateCharges, x.CollectedOnline, x.CollectedOnlineLateCharges, x.PlatformCommission, x.GatewayCost, x.Net,
        x.OnlineApproved, x.OnlineSettled, x.OnlinePendingSettlement, x.GatewayCostPendingPayments);

    private static MonthlyPointResponse ToResponse(MonthlyPoint x) => new(x.Month, x.Issued, x.CollectedExternal, x.CollectedOnline, x.Outstanding);
}
