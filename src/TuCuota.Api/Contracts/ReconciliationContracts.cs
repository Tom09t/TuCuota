namespace TuCuota.Api.Contracts;

public sealed record OnlineSettlementResponse(Guid Id, Guid DisciplineId, Guid CheckoutId, Guid PaymentId, string Provider, string ExternalReference,
    string? ProviderPaymentId, string? Recipient, DateTimeOffset ApprovedAt, DateOnly PaidOn, decimal ExpectedGross, decimal ExpectedPlatformFee,
    decimal FeesAmount, string Currency, string Status, decimal? SettledGross, decimal? GatewayFee, decimal? PlatformFee, decimal? NetAmount,
    DateTimeOffset? ExpectedReleaseAt, DateTimeOffset? SettledAt, DateTimeOffset? LastCheckedAt, string? LastError);

public sealed record ReconciliationDifferenceResponse(Guid Id, Guid ClubId, Guid DisciplineId, string Provider, string Kind, Guid CheckoutId, Guid? PaymentId,
    string OperationReference, string? Recipient, decimal ExpectedAmount, decimal? SettledAmount, decimal DifferenceAmount, string? Detail, string Status,
    DateTimeOffset DetectedAt, DateTimeOffset LastSeenAt, DateTimeOffset? ClearedAt, DateTimeOffset? AlertedAt, string? ReviewStartedBy,
    DateTimeOffset? ReviewStartedAt, Guid? ResolutionTypeId, string? ResolutionTypeName, string? ResolutionTypeDescription, string? ResolutionReason,
    string? ResolvedBy, DateTimeOffset? ResolvedAt, Guid? ReopenedFromId, string? ReopenReason, Guid? ReopenedById);

public sealed record ReconciliationRunResponse(Guid Id, Guid DisciplineId, string Provider, string Trigger, DateTimeOffset? ScheduledFor, string Mode,
    DateOnly? From, DateOnly? To, string? Operation, string? RequestedBy, string? RequestedRole, DateTimeOffset StartedAt, DateTimeOffset? FinishedAt,
    string Result, int Processed, int Settled, int Pending, int Missing, int Reversed, int Errors, int DifferencesCreated, int DifferencesUpdated,
    string? ErrorSummary);

public sealed record ReconciliationRunItemResponse(Guid CheckoutId, string Outcome, string? Detail, DateTimeOffset CheckedAt);

/// <summary><c>Mode</c>: <c>AllPending</c>, <c>DateRange</c> (con <c>From</c> y <c>To</c>) u <c>Operation</c> (checkout, pago o referencia).</summary>
public sealed record StartReconciliationRunRequest(string Mode, DateOnly? From = null, DateOnly? To = null, string? Operation = null, Guid? DisciplineId = null);

public sealed record ResolveDifferenceRequest(Guid? ResolutionTypeId, string? Reason);
public sealed record ReopenDifferenceRequest(string? Reason);

public sealed record ResolutionTypeResponse(Guid Id, string Name, string Description, bool IsActive, DateTimeOffset UpdatedAt);
public sealed record SaveResolutionTypeRequest(string Name, string Description, bool IsActive = true);
public sealed record ResolutionTypeChangeResponse(Guid ResolutionTypeId, string ChangedBy, DateTimeOffset ChangedAt, string? Before, string After);

public sealed record ReconciliationSettingResponse(int IntervalHours, int AlertDays, string ChangedBy, DateTimeOffset ChangedAt, string? Reason);
public sealed record ReconciliationSettingsStatusResponse(ReconciliationSettingResponse Current, IReadOnlyList<ReconciliationSettingResponse> History,
    IReadOnlyList<int> AllowedIntervals, int MinAlertDays, int MaxAlertDays);
public sealed record SetReconciliationSettingRequest(int IntervalHours, int AlertDays, string? Reason);

public sealed record InternalNotificationResponse(Guid Id, Guid ClubId, Guid DisciplineId, Guid IncidentId, string Type, string Title, string Detail,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? ReadAt, DateTimeOffset? ResolvedAt, string IncidentStatus, int Occurrences,
    string? ResolutionSource);

public sealed record ResolveIncidentRequest(string? Note);
