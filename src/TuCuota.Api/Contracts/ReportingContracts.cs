namespace TuCuota.Api.Contracts;

/// <summary>Indicadores financieros básicos. Importes en <c>Currency</c>; pagos externos y online siempre separados (SPEC-008).</summary>
public sealed record FinancialDashboardResponse(DateOnly From, DateOnly To, Guid? CategoryId, DateOnly AsOf, DateTimeOffset GeneratedAt,
    string Currency, DashboardTotalsResponse Totals, IReadOnlyList<MonthlyPointResponse> Evolution, IReadOnlyList<DisciplineDashboardResponse> Disciplines);
public sealed record DisciplineDashboardResponse(Guid DisciplineId, string DisciplineName, DashboardTotalsResponse Totals,
    IReadOnlyList<MonthlyPointResponse> Evolution);
/// <summary><c>PlatformCommission</c> y <c>GatewayCost</c> son <c>null</c> mientras no estén disponibles (sin pasarela hasta R6).</summary>
public sealed record DashboardTotalsResponse(int ActivePlayers, int FeesIssued, decimal NominalBaseAmount, decimal NominalAmount, int FeesPaid,
    int FeesPending, int FeesOverdue, decimal PendingNotDue, decimal OverdueAmount, decimal OverdueLateCharges, decimal OverdueTotal,
    int Payments, decimal CollectedExternal, decimal CollectedExternalLateCharges, decimal CollectedOnline, decimal CollectedOnlineLateCharges,
    decimal? PlatformCommission, decimal? GatewayCost, decimal Net);
public sealed record MonthlyPointResponse(DateOnly Month, decimal Issued, decimal CollectedExternal, decimal CollectedOnline, decimal Outstanding);
