namespace TuCuota.Modules.Reporting.Dashboards;

/// <summary>Hecho de cuota proyectado por la capa de composición desde Billing. Reporting no es dueño de la cuota (ADR-0006).</summary>
/// <param name="TotalDueAsOf">Importe exigible a la fecha de corte (cuota + recargo); sólo relevante si está pendiente.</param>
public sealed record FeeFact(Guid FeeId, Guid DisciplineId, Guid CategoryId, DateOnly Period, DateOnly DueDate, decimal BaseAmount,
    decimal Amount, bool IsPaid, decimal TotalDueAsOf);

/// <summary>Imputación de un pago a una cuota, proyectada desde Payments.</summary>
public sealed record CollectionFact(Guid PaymentId, Guid FeeId, Guid DisciplineId, Guid CategoryId, string Origin, DateOnly PaidOn,
    decimal FeeAmount, decimal LateCharge, decimal Amount);

/// <summary>
/// R6.7 — Cobro online con su liquidación conciliada. <c>Gross</c> es lo que pagó el responsable (cuotas + cargo de servicio); <c>GatewayFee</c> y
/// <c>NetAmount</c> son <c>null</c> mientras la pasarela no los informe.
/// </summary>
public sealed record OnlineSettlementFact(Guid PaymentId, Guid DisciplineId, decimal Gross, decimal ServiceCharge, bool Settled, decimal? GatewayFee,
    decimal? NetAmount);

public sealed record ActivePlayerFact(Guid EnrollmentId, Guid DisciplineId, Guid CategoryId);

public sealed record DashboardFilter(DateOnly From, DateOnly To, Guid? CategoryId, DateOnly AsOf);

public sealed record DashboardTotals(int ActivePlayers, int FeesIssued, decimal NominalBaseAmount, decimal NominalAmount, int FeesPaid,
    int FeesPending, int FeesOverdue, decimal PendingNotDue, decimal OverdueAmount, decimal OverdueLateCharges, decimal OverdueTotal,
    int Payments, decimal CollectedExternal, decimal CollectedExternalLateCharges, decimal CollectedOnline, decimal CollectedOnlineLateCharges,
    decimal? PlatformCommission, decimal? GatewayCost, decimal Net, decimal OnlineApproved = 0m, decimal OnlineSettled = 0m,
    decimal OnlinePendingSettlement = 0m, int GatewayCostPendingPayments = 0);

public sealed record MonthlyPoint(DateOnly Month, decimal Issued, decimal CollectedExternal, decimal CollectedOnline, decimal Outstanding);

public sealed record DisciplineDashboard(Guid DisciplineId, DashboardTotals Totals, IReadOnlyList<MonthlyPoint> Evolution);

public sealed record ClubDashboard(DashboardTotals Totals, IReadOnlyList<MonthlyPoint> Evolution, IReadOnlyList<DisciplineDashboard> Disciplines);

/// <summary>
/// Indicadores financieros básicos por disciplina (SPEC-008). Cálculo puro y determinístico:
/// <list type="bullet">
/// <item>Cuotas emitidas, deuda y pendientes: cuotas cuyo <c>Period</c> cae en el rango; vencida si <c>DueDate</c> &lt; corte.</item>
/// <item>Recaudación: imputaciones cuya fecha de pago cae en el rango, separadas por origen (SPEC-008: nunca mezcladas).</item>
/// <item>Cada imputación y cada cuota se cuentan una sola vez; el consolidado es la suma de disciplinas (AC-008-10).</item>
/// <item>R6.7: comisión de plataforma = cargo de servicio que paga el responsable además de la cuota (E2), informativa; costo de pasarela = el
/// informado en la liquidación (lo absorbe la disciplina). Sin cobros online son <c>null</c>; el costo también mientras ninguno esté informado.</item>
/// <item>Neto = recaudado − costo de pasarela disponible. Aprobado y liquidado online se muestran por separado (AC-009-04).</item>
/// </list>
/// </summary>
public static class DisciplineDashboardCalculator
{
    public const string ExternalOrigin = "External";
    public const string GatewayOrigin = "Gateway";

    public static ClubDashboard Calculate(DashboardFilter filter, IReadOnlyCollection<Guid> disciplineIds, IEnumerable<FeeFact> fees,
        IEnumerable<CollectionFact> collections, IEnumerable<ActivePlayerFact> players, IEnumerable<OnlineSettlementFact>? online = null)
    {
        var onlineFacts = (online ?? []).DistinctBy(x => x.PaymentId).ToList();
        var from = MonthStart(filter.From); var to = MonthStart(filter.To);
        if (to < from) throw new ArgumentException("The range end precedes its start.", nameof(filter));
        var lastDay = to.AddMonths(1).AddDays(-1);
        bool InCategory(Guid categoryId) => filter.CategoryId is null || filter.CategoryId == categoryId;

        var scopedFees = fees.Where(x => InCategory(x.CategoryId) && x.Period >= from && x.Period <= to).DistinctBy(x => x.FeeId).ToList();
        var scopedCollections = collections.Where(x => InCategory(x.CategoryId) && x.PaidOn >= from && x.PaidOn <= lastDay)
            .DistinctBy(x => (x.PaymentId, x.FeeId)).ToList();
        var scopedPlayers = players.Where(x => InCategory(x.CategoryId)).DistinctBy(x => x.EnrollmentId).ToList();
        var months = Enumerable.Range(0, (to.Year - from.Year) * 12 + to.Month - from.Month + 1).Select(from.AddMonths).ToList();

        var disciplines = disciplineIds.Distinct().OrderBy(x => x).Select(id =>
        {
            var f = scopedFees.Where(x => x.DisciplineId == id).ToList();
            var c = scopedCollections.Where(x => x.DisciplineId == id).ToList();
            return new DisciplineDashboard(id, Totals(f, c, scopedPlayers.Count(x => x.DisciplineId == id), filter.AsOf, OnlineFor(c)), Evolution(months, f, c));
        }).ToList();
        var allFees = scopedFees.Where(x => disciplines.Any(d => d.DisciplineId == x.DisciplineId)).ToList();
        var allCollections = scopedCollections.Where(x => disciplines.Any(d => d.DisciplineId == x.DisciplineId)).ToList();
        return new ClubDashboard(Totals(allFees, allCollections, disciplines.Sum(x => x.Totals.ActivePlayers), filter.AsOf, OnlineFor(allCollections)),
            Evolution(months, allFees, allCollections), disciplines);

        // Un cobro online entra si alguna de sus imputaciones está en el alcance (rango y categoría), una sola vez.
        List<OnlineSettlementFact> OnlineFor(List<CollectionFact> scoped)
        {
            var ids = scoped.Where(x => x.Origin == GatewayOrigin).Select(x => x.PaymentId).ToHashSet();
            return onlineFacts.Where(x => ids.Contains(x.PaymentId)).ToList();
        }
    }

    public static DateOnly MonthStart(DateOnly value) => new(value.Year, value.Month, 1);

    private static DashboardTotals Totals(List<FeeFact> fees, List<CollectionFact> collections, int activePlayers, DateOnly asOf,
        List<OnlineSettlementFact> settlements)
    {
        var pending = fees.Where(x => !x.IsPaid).ToList();
        var overdue = pending.Where(x => x.DueDate < asOf).ToList();
        var external = collections.Where(x => x.Origin == ExternalOrigin).ToList();
        var online = collections.Where(x => x.Origin == GatewayOrigin).ToList();
        var knownCost = settlements.Where(x => x.GatewayFee is not null).ToList();
        decimal? commission = settlements.Count == 0 ? null : settlements.Sum(x => x.ServiceCharge);
        decimal? gatewayCost = knownCost.Count == 0 ? null : knownCost.Sum(x => x.GatewayFee!.Value);
        var collected = external.Sum(x => x.Amount) + online.Sum(x => x.Amount);
        return new DashboardTotals(activePlayers, fees.Count, fees.Sum(x => x.BaseAmount), fees.Sum(x => x.Amount), fees.Count(x => x.IsPaid),
            pending.Count, overdue.Count, pending.Where(x => x.DueDate >= asOf).Sum(x => x.Amount), overdue.Sum(x => x.Amount),
            overdue.Sum(x => x.TotalDueAsOf - x.Amount), overdue.Sum(x => x.TotalDueAsOf), collections.Select(x => x.PaymentId).Distinct().Count(),
            external.Sum(x => x.Amount), external.Sum(x => x.LateCharge), online.Sum(x => x.Amount), online.Sum(x => x.LateCharge),
            commission, gatewayCost, collected - (gatewayCost ?? 0m), settlements.Sum(x => x.Gross),
            settlements.Where(x => x.Settled).Sum(x => x.NetAmount ?? 0m), settlements.Where(x => !x.Settled).Sum(x => x.Gross), settlements.Count - knownCost.Count);
    }

    private static List<MonthlyPoint> Evolution(List<DateOnly> months, List<FeeFact> fees, List<CollectionFact> collections) =>
        months.Select(month => new MonthlyPoint(month,
            fees.Where(x => x.Period == month).Sum(x => x.Amount),
            collections.Where(x => x.Origin == ExternalOrigin && MonthStart(x.PaidOn) == month).Sum(x => x.Amount),
            collections.Where(x => x.Origin == GatewayOrigin && MonthStart(x.PaidOn) == month).Sum(x => x.Amount),
            fees.Where(x => x.Period == month && !x.IsPaid).Sum(x => x.Amount))).ToList();
}
