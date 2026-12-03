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

/// <summary>R6.3 — Cuenta receptora de la disciplina, sin tokens.</summary>
public sealed record GatewayConnectionResponse(Guid Id, string Provider, string Status, string SellerAccountId, string SellerLabel, DateTimeOffset TokenExpiresAt,
    DateTimeOffset? LastRefreshedAt, DateTimeOffset ActivatedAt, string ActivatedBy, DateTimeOffset? EndedAt, string? EndReason);

public sealed record GatewayConnectionStatusResponse(bool GatewayConfigured, string? Provider, bool Operational, bool CanManage,
    GatewayConnectionResponse? Active, List<GatewayConnectionResponse> History);

public sealed record StartGatewayConnectionResponse(Guid ChallengeId, int ExpiresInSeconds, int ResendAfterSeconds, string MaskedEmail);

public sealed record VerifyGatewayConnectionRequest(Guid ChallengeId, string? Code);

public sealed record VerifyGatewayConnectionResponse(string AuthorizationUrl);

public sealed record RevokeGatewayConnectionRequest(string? Reason);

/// <summary>Sólo simulador: la persona inicia sesión en la pasarela con una cuenta y autoriza (o rechaza) a TuCuota.</summary>
public sealed record SimulatedAuthorizeRequest(string? State, string? RedirectUri, string? SellerAccountId, string? SellerLabel, bool Deny = false);

public sealed record SimulatedAuthorizeResponse(string RedirectUrl);
