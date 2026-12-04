namespace TuCuota.Api.Contracts;

/// <summary>Mínimo: porcentaje (0–100) del total de cuotas pagadas del mes que debe cobrarse por la plataforma. Cargo: porcentaje de la cuota promedio por faltante (5 por defecto).</summary>
public sealed record ContractConditionsDto(decimal MinimumPercentage, decimal PenaltyRate = 5m);
public sealed record CreateCommercialContractRequest(Guid? DisciplineId, string ResponsibleName, DateOnly StartMonth, DateOnly? EndDate,
    ContractConditionsDto Conditions, DateOnly? GraceEndMonth);
public sealed record ChangeContractConditionsRequest(ContractConditionsDto Conditions, long ExpectedVersion);
public sealed record ChangeContractGraceRequest(DateOnly? GraceEndMonth, long ExpectedVersion);
public sealed record EditContractVersionRequest(DateOnly StartMonth, DateOnly? EndDate, ContractConditionsDto Conditions, long ExpectedVersion);
public sealed record ConfirmContractVersionRequest(long ExpectedVersion);
public sealed record CancelContractVersionRequest(string Reason, long ExpectedVersion);
public sealed record AuthorizeContinuityRequest(DateOnly Until, long ExpectedVersion);
public sealed record ContractVersionResponse(Guid Id, int Number, string Status, DateOnly StartMonth, DateOnly? EndDate, decimal MinimumPercentage,
    decimal PenaltyRate, Guid? CopiedFromVersionId, string? CancellationReason, string? ConfirmedBy, DateTimeOffset? ConfirmedAt,
    string? CancelledBy, DateTimeOffset? CancelledAt, long Version);
public sealed record CommercialContractResponse(Guid Id, Guid ClubId, Guid? DisciplineId, string ResponsibleName, DateOnly? GraceEndMonth,
    DateOnly? ContinuityUntil, DateOnly? ExpiryDate, Guid? CurrentVersionId, long Version, IReadOnlyList<ContractVersionResponse> Versions);
public sealed record ContractChangeResponse(Guid Id, Guid? ContractVersionId, string Kind, string? PreviousValues, string NewValues, string? Reason,
    string ChangedBy, DateTimeOffset ChangedAt);
public sealed record CommercialAlertResponse(Guid Id, Guid ClubId, Guid? DisciplineId, Guid ContractId, string Kind, DateOnly TargetDate,
    int ThresholdDays, string ResponsibleName, DateTimeOffset CreatedAt);
public sealed record SettlementResponse(Guid Id, Guid ContractId, Guid? DisciplineId, DateOnly Month, string ResponsibleName, decimal OriginalAmount,
    decimal? FinalAmount, string Status, string? Decision, string? Justification, string? DecidedBy, DateTimeOffset? DecidedAt, DateOnly? DueDate,
    string? PaymentMethod, DateOnly? PaidOn, string? PaymentRecordedBy, long Version);
public sealed record DecideSettlementRequest(string Decision, decimal? FinalAmount, string? Justification, long ExpectedVersion);
public sealed record RecordSettlementPaymentRequest(string Method, DateOnly PaidOn, long ExpectedVersion);
public sealed record MonthlyClosureResponse(Guid Id, Guid ContractId, Guid ContractVersionId, DateOnly Month, int CountedPayments, int TotalPaidFees,
    decimal MinimumPercentage, int MinimumPayments, int MissingPayments, decimal AverageFeeAmount, decimal PenaltyRate, bool GraceExempt, decimal Charge, Guid? SettlementId, DateTimeOffset ClosedAt);
public sealed record SuspendResponsibleRequest(string Reason);
public sealed record ReactivateResponsibleRequest(bool EnableRegularization);
public sealed record SuspensionResponse(Guid Id, Guid ContractId, Guid? DisciplineId, DateOnly SuspendedOn, string Reason, string SuspendedBy,
    DateOnly? ReactivatedOn, string? ReactivatedBy, bool? RegularizationEnabled, IReadOnlyList<DateOnly> RegularizableMonths);
