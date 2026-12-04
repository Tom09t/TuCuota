namespace TuCuota.Modules.Commercial.Domain;

public static class ContractVersionStatuses
{
    public const string Draft = "Draft";
    public const string Confirmed = "Confirmed";
    public const string Cancelled = "Cancelled";
}

/// <summary>
/// Condiciones comerciales aprobadas el 2026-12-04: el mínimo es un porcentaje del total de cuotas pagadas en el mes que
/// deben cobrarse por la plataforma, y el cargo es faltantes × cuota promedio pagada del mes × tasa (5% por defecto).
/// </summary>
public static class CommercialDefaults
{
    public const decimal PenaltyRate = 5m;
}

public static class CommercialAlertKinds
{
    public const string ContractExpiry = "ContractExpiry";
    public const string ContinuityExpiry = "ContinuityExpiry";
}

/// <summary>Contrato comercial de un responsable: el club completo o una disciplina independiente.</summary>
public sealed class CommercialContract
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public Guid? DisciplineId { get; init; }
    public required string ResponsibleName { get; set; }
    public DateOnly? GraceEndMonth { get; set; }
    public DateOnly? ContinuityUntil { get; set; }
    public required string CreatedBy { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }
    public required long Version { get; set; }
}

/// <summary>Versión contractual. Rige meses completos desde <see cref="StartMonth"/>; las confirmadas no se superponen.</summary>
public sealed class ContractVersion
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public Guid? DisciplineId { get; init; }
    public required Guid ContractId { get; init; }
    public required int Number { get; init; }
    public required string Status { get; set; }
    public required DateOnly StartMonth { get; set; }
    public DateOnly? EndDate { get; set; }
    /// <summary>Porcentaje (0–100) del total de cuotas pagadas del mes que debe cobrarse por la plataforma.</summary>
    public required decimal MinimumPercentage { get; set; }
    /// <summary>Porcentaje (0–100) de la cuota promedio que se cobra por cada pago faltante.</summary>
    public required decimal PenaltyRate { get; set; }
    public Guid? CopiedFromVersionId { get; init; }
    public string? CancellationReason { get; set; }
    public string? ConfirmedBy { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public string? CancelledBy { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }
    public required string CreatedBy { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }
    public required long Version { get; set; }
}

/// <summary>Historial append-only de cambios de condiciones, gracia, continuidad y versiones.</summary>
public sealed class ContractChange
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public Guid? DisciplineId { get; init; }
    public required Guid ContractId { get; init; }
    public Guid? ContractVersionId { get; init; }
    public required string Kind { get; init; }
    public string? PreviousValues { get; init; }
    public required string NewValues { get; init; }
    public string? Reason { get; init; }
    public required string ChangedBy { get; init; }
    public required DateTimeOffset ChangedAt { get; init; }
}

/// <summary>Mes que conserva la exención de gracia aunque luego se acorte la gracia (CON-021).</summary>
public sealed class GraceExemptMonth
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public Guid? DisciplineId { get; init; }
    public required Guid ContractId { get; init; }
    public required DateOnly Month { get; init; }
    public required string RecordedBy { get; init; }
    public required DateTimeOffset RecordedAt { get; init; }
}

/// <summary>Alerta comercial informativa para el superadministrador; nunca modifica contratos.</summary>
public sealed class CommercialAlert
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public Guid? DisciplineId { get; init; }
    public required Guid ContractId { get; init; }
    public required string Kind { get; init; }
    public required DateOnly TargetDate { get; init; }
    public required int ThresholdDays { get; init; }
    public required string ResponsibleName { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? ResolvedAt { get; set; }
}

public sealed class CommercialAuditEvent
{
    public required Guid AuditId { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
    public required Guid ClubId { get; init; }
    public Guid? DisciplineId { get; init; }
    public required string ActorId { get; init; }
    public required string ActorType { get; init; }
    public string? SessionId { get; init; }
    public required string Action { get; init; }
    public required string ResourceType { get; init; }
    public required string ResourceId { get; init; }
    public required string Result { get; init; }
    public string? PreviousValues { get; init; }
    public string? NewValues { get; init; }
    public required string CorrelationId { get; init; }
    public required int SchemaVersion { get; init; }
}
