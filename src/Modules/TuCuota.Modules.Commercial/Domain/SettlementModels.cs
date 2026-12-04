namespace TuCuota.Modules.Commercial.Domain;

public static class SettlementStatuses
{
    public const string PendingApproval = "PendingApproval";
    public const string Pending = "Pending";
    public const string Overdue = "Overdue";
    public const string Paid = "Paid";
    public const string Forgiven = "Forgiven";
}

public static class SettlementDecisions
{
    public const string Approved = "Approved";
    public const string Adjusted = "Adjusted";
    public const string Forgiven = "Forgiven";
}

/// <summary>Cuota cancelada por pasarela computada una sola vez en el mes calendario de su confirmación (CON-017).</summary>
public sealed class CountedPayment
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public Guid? DisciplineId { get; init; }
    public required Guid ContractId { get; init; }
    public required Guid FeeId { get; init; }
    public required Guid FeeDisciplineId { get; init; }
    public required string GatewayOperationId { get; init; }
    public required DateTimeOffset ConfirmedAt { get; init; }
    public required DateOnly Month { get; init; }
    public required DateTimeOffset RecordedAt { get; init; }
}

/// <summary>Resultado del cierre mensual de un contrato; uno por contrato y mes.</summary>
public sealed class MonthlyClosure
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public Guid? DisciplineId { get; init; }
    public required Guid ContractId { get; init; }
    public required Guid ContractVersionId { get; init; }
    public required DateOnly Month { get; init; }
    /// <summary>Cuotas pagadas por la plataforma en el mes (CON-017).</summary>
    public required int CountedPayments { get; init; }
    /// <summary>Total de cuotas pagadas en el mes por cualquier medio, base del porcentaje.</summary>
    public required int TotalPaidFees { get; init; }
    public required decimal MinimumPercentage { get; init; }
    /// <summary>Pagos por plataforma exigidos: total × porcentaje, redondeado hacia arriba.</summary>
    public required int MinimumPayments { get; init; }
    public required int MissingPayments { get; init; }
    /// <summary>Promedio del importe de las cuotas pagadas del mes (sin recargos).</summary>
    public required decimal AverageFeeAmount { get; init; }
    public required decimal PenaltyRate { get; init; }
    public required bool GraceExempt { get; init; }
    public required decimal Charge { get; init; }
    public Guid? SettlementId { get; init; }
    public required DateTimeOffset ClosedAt { get; init; }
}

/// <summary>Liquidación comercial del responsable. El importe original nunca se sobrescribe.</summary>
public sealed class Settlement
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public Guid? DisciplineId { get; init; }
    public required Guid ContractId { get; init; }
    public required Guid ClosureId { get; init; }
    public required DateOnly Month { get; init; }
    public required string ResponsibleName { get; init; }
    public required decimal OriginalAmount { get; init; }
    public decimal? FinalAmount { get; set; }
    public required string Status { get; set; }
    public string? Decision { get; set; }
    public string? Justification { get; set; }
    public string? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public DateOnly? DueDate { get; set; }
    public string? PaymentMethod { get; set; }
    public DateOnly? PaidOn { get; set; }
    public string? PaymentRecordedBy { get; set; }
    public DateTimeOffset? PaymentRecordedAt { get; set; }
    public DateTimeOffset? OverdueAlertedAt { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required long Version { get; set; }
}

/// <summary>Suspensión comercial decidida por el superadministrador; nunca automática.</summary>
public sealed class CommercialSuspension
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public Guid? DisciplineId { get; init; }
    public required Guid ContractId { get; init; }
    public required DateOnly SuspendedOn { get; init; }
    public required string Reason { get; init; }
    public required string SuspendedBy { get; init; }
    public DateOnly? ReactivatedOn { get; set; }
    public string? ReactivatedBy { get; set; }
    public bool? RegularizationEnabled { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required long Version { get; set; }
}
