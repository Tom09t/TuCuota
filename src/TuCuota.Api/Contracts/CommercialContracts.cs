namespace TuCuota.Api.Contracts;

public sealed record ContractConditionsDto(int MinimumPayments, string PenaltyMode, decimal PenaltyAmount);
public sealed record CreateCommercialContractRequest(Guid? DisciplineId, string ResponsibleName, DateOnly StartMonth, DateOnly? EndDate,
    ContractConditionsDto Conditions, DateOnly? GraceEndMonth);
public sealed record ChangeContractConditionsRequest(ContractConditionsDto Conditions, long ExpectedVersion);
public sealed record ChangeContractGraceRequest(DateOnly? GraceEndMonth, long ExpectedVersion);
public sealed record EditContractVersionRequest(DateOnly StartMonth, DateOnly? EndDate, ContractConditionsDto Conditions, long ExpectedVersion);
public sealed record ConfirmContractVersionRequest(long ExpectedVersion);
public sealed record CancelContractVersionRequest(string Reason, long ExpectedVersion);
public sealed record AuthorizeContinuityRequest(DateOnly Until, long ExpectedVersion);
public sealed record ContractVersionResponse(Guid Id, int Number, string Status, DateOnly StartMonth, DateOnly? EndDate, int MinimumPayments,
    string PenaltyMode, decimal PenaltyAmount, Guid? CopiedFromVersionId, string? CancellationReason, string? ConfirmedBy, DateTimeOffset? ConfirmedAt,
    string? CancelledBy, DateTimeOffset? CancelledAt, long Version);
public sealed record CommercialContractResponse(Guid Id, Guid ClubId, Guid? DisciplineId, string ResponsibleName, DateOnly? GraceEndMonth,
    DateOnly? ContinuityUntil, DateOnly? ExpiryDate, Guid? CurrentVersionId, long Version, IReadOnlyList<ContractVersionResponse> Versions);
public sealed record ContractChangeResponse(Guid Id, Guid? ContractVersionId, string Kind, string? PreviousValues, string NewValues, string? Reason,
    string ChangedBy, DateTimeOffset ChangedAt);
public sealed record CommercialAlertResponse(Guid Id, Guid ClubId, Guid? DisciplineId, Guid ContractId, string Kind, DateOnly TargetDate,
    int ThresholdDays, string ResponsibleName, DateTimeOffset CreatedAt);
