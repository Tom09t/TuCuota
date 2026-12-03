namespace TuCuota.Api.Contracts;

/// <summary>Indicadores financieros básicos. Importes en <c>Currency</c>; pagos externos y online siempre separados (SPEC-008).</summary>
public sealed record FinancialDashboardResponse(DateOnly From, DateOnly To, Guid? CategoryId, DateOnly AsOf, DateTimeOffset GeneratedAt,
    string Currency, DashboardTotalsResponse Totals, IReadOnlyList<MonthlyPointResponse> Evolution, IReadOnlyList<DisciplineDashboardResponse> Disciplines);
public sealed record DisciplineDashboardResponse(Guid DisciplineId, string DisciplineName, DashboardTotalsResponse Totals,
    IReadOnlyList<MonthlyPointResponse> Evolution);
/// <summary>
/// <c>PlatformCommission</c> (cargo de servicio que paga el responsable, E2) y <c>GatewayCost</c> (informado por la liquidación) son <c>null</c> sin
/// cobros online; el costo también mientras la pasarela no lo informe. <c>Net</c> = recaudado − costo de pasarela disponible (R6.7).
/// </summary>
public sealed record DashboardTotalsResponse(int ActivePlayers, int FeesIssued, decimal NominalBaseAmount, decimal NominalAmount, int FeesPaid,
    int FeesPending, int FeesOverdue, decimal PendingNotDue, decimal OverdueAmount, decimal OverdueLateCharges, decimal OverdueTotal,
    int Payments, decimal CollectedExternal, decimal CollectedExternalLateCharges, decimal CollectedOnline, decimal CollectedOnlineLateCharges,
    decimal? PlatformCommission, decimal? GatewayCost, decimal Net, decimal OnlineApproved, decimal OnlineSettled, decimal OnlinePendingSettlement,
    int GatewayCostPendingPayments);
public sealed record MonthlyPointResponse(DateOnly Month, decimal Issued, decimal CollectedExternal, decimal CollectedOnline, decimal Outstanding);
