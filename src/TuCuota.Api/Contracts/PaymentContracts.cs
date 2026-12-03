namespace TuCuota.Api.Contracts;

public sealed record RegisterExternalPaymentRequest(IReadOnlyList<Guid> FeeIds, string Method, string? MethodDetail,
    DateOnly PaidOn, decimal Amount, string? Notes);
public sealed record PaymentAllocationResponse(Guid FeeId, Guid EnrollmentId, DateOnly Period, decimal FeeAmount, decimal LateCharge,
    decimal Amount, string Currency);
public sealed record PaymentResponse(Guid Id, Guid ClubId, Guid DisciplineId, string Origin, string Method, string? MethodDetail,
    DateOnly PaidOn, decimal Amount, string Currency, string Status, string RegisteredBy, string RegisteredByRole,
    DateTimeOffset RegisteredAt, string? Notes, IReadOnlyList<PaymentAllocationResponse> Allocations, PaymentReversalResponse? Reversal = null);
public sealed record ReversePaymentRequest(string Reason);
public sealed record PaymentReversalResponse(Guid Id, string Reason, string ReversedBy, string ReversedByRole, DateTimeOffset ReversedAt);

// R6.1 — Checkout online (E1–E3).
public sealed record CreatePortalCheckoutRequest(IReadOnlyList<Guid> FeeIds);
public sealed record OnlineCheckoutItemResponse(Guid FeeId, Guid EnrollmentId, DateOnly Period, decimal FeeAmount, decimal LateCharge, decimal Amount,
    decimal ServiceCharge);
public sealed record OnlineCheckoutResponse(Guid Id, Guid DisciplineId, string Provider, string Status, string? StatusDetail, string Currency,
    decimal FeesTotal, decimal ServiceCharge, decimal ServiceChargeRate, decimal Total, DateOnly PricedOn, DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt, string? RedirectUrl, Guid? PaymentId, DateTimeOffset? ResolvedAt, DateTimeOffset? LastSyncedAt,
    IReadOnlyList<OnlineCheckoutItemResponse> Items);
public sealed record SimulatedCheckoutResponse(string ProviderReference, string Status, string Currency, decimal Total, decimal MarketplaceFee,
    DateTimeOffset ExpiresAt, string ReturnUrl, IReadOnlyList<SimulatedCheckoutItemResponse> Items);
public sealed record SimulatedCheckoutItemResponse(string Title, decimal Amount);
public sealed record ResolveSimulatedCheckoutRequest(string Outcome, decimal? PaidAmount, bool? Notify = null);

// E2 — Costo estimado de pasarela y desglose de neto.
public sealed record SetGatewayCostRateRequest(string Provider, decimal Rate, string? Notes);
public sealed record GatewayCostRateResponse(Guid Id, string Provider, decimal Rate, DateTimeOffset EffectiveFrom, string SetBy, string? Notes);
public sealed record OnlineNetEstimateResponse(string Provider, bool OnlinePaymentAvailable, decimal Amount, decimal ServiceChargeRate,
    decimal ServiceCharge, decimal PayerTotal, decimal? GatewayRate, decimal? EstimatedGatewayCost, decimal? EstimatedNet);
