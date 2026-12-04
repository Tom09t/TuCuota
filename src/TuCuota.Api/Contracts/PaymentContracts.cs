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
/// <summary><c>Channel</c>: <c>Redirect</c> (página de la pasarela, por defecto) o <c>Qr</c> (código para escanear con cualquier billetera).</summary>
public sealed record CreatePortalCheckoutRequest(IReadOnlyList<Guid> FeeIds, string? Channel = null);
public sealed record OnlineCheckoutItemResponse(Guid FeeId, Guid EnrollmentId, DateOnly Period, decimal FeeAmount, decimal LateCharge, decimal Amount,
    decimal ServiceCharge);
public sealed record OnlineCheckoutResponse(Guid Id, Guid DisciplineId, string Provider, string Status, string? StatusDetail, string Currency,
    decimal FeesTotal, decimal ServiceCharge, decimal ServiceChargeRate, decimal Total, DateOnly PricedOn, DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt, string? RedirectUrl, Guid? PaymentId, DateTimeOffset? ResolvedAt, DateTimeOffset? LastSyncedAt,
    IReadOnlyList<OnlineCheckoutItemResponse> Items, string Channel = "Redirect", string? QrData = null);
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
    DateTimeOffset? LastRefreshedAt, DateTimeOffset ActivatedAt, string ActivatedBy, DateTimeOffset? EndedAt, string? EndReason,
    string Health, int ConsecutiveFailures, DateTimeOffset? LastCheckedAt, string? LastCheckError, DateTimeOffset? HealthChangedAt,
    bool QrEnabled = false, string? QrAddress = null, DateTimeOffset? QrConfiguredAt = null);

/// <summary>
/// R6.5: <c>Operational</c> indica si la disciplina puede iniciar cobros ahora; <c>UnavailableReason</c> explica por qué no
/// (sin cuenta, suspendida, validándose tras una reactivación o bloqueo global del proveedor).
/// </summary>
public sealed record GatewayConnectionStatusResponse(bool GatewayConfigured, string? Provider, bool Operational, bool CanManage,
    GatewayConnectionResponse? Active, List<GatewayConnectionResponse> History, string? UnavailableReason = null, bool LinkingAllowed = true,
    string ProviderBlock = "None");

/// <summary>R6.5 — Configuración global de un proveedor (sólo superadministrador; SPEC-018).</summary>
public sealed record GatewayProviderSettingResponse(Guid? Id, string Provider, bool CatalogEnabled, string GlobalBlock, int MonitorIntervalMinutes,
    int FailureThreshold, DateTimeOffset? RevalidateSince, string Reason, string SetBy, DateTimeOffset? SetAt, int UncertainAlertHours);

public sealed record GatewayProviderStatusResponse(GatewayProviderSettingResponse Current, List<GatewayProviderSettingResponse> History);

public sealed record SetGatewayProviderSettingRequest(bool CatalogEnabled, string? GlobalBlock, int MonitorIntervalMinutes, int FailureThreshold, string? Reason,
    int? UncertainAlertHours = null);

public sealed record StartGatewayConnectionResponse(Guid ChallengeId, int ExpiresInSeconds, int ResendAfterSeconds, string MaskedEmail);

public sealed record VerifyGatewayConnectionRequest(Guid ChallengeId, string? Code);

public sealed record VerifyGatewayConnectionResponse(string AuthorizationUrl);

public sealed record RevokeGatewayConnectionRequest(string? Reason);

/// <summary>Domicilio de la sucursal para cobrar con QR. La pasarela lo exige (datos impositivos).</summary>
public sealed record ConfigureQrRequest(string? Name, string? StreetName, string? StreetNumber, string? CityName, string? StateName, decimal? Latitude = null,
    decimal? Longitude = null);

/// <summary>Sólo simulador: la persona inicia sesión en la pasarela con una cuenta y autoriza (o rechaza) a TuCuota.</summary>
public sealed record SimulatedAuthorizeRequest(string? State, string? RedirectUri, string? SellerAccountId, string? SellerLabel, bool Deny = false);

public sealed record SimulatedAuthorizeResponse(string RedirectUrl);

public sealed record SimulatedSellerHealthRequest(bool CanCollect);

/// <summary>R6.6 — Evidencia financiera de un pago incierto (SPEC-020), sin contenido ni claves.</summary>
public sealed record FinancialEvidenceResponse(Guid Id, Guid CheckoutId, Guid RootId, Guid? PreviousVersionId, int Version, string Kind, string FileName,
    string ContentType, long SizeBytes, string Sha256, string? CorrectionReason, string UploadedBy, string UploadedByRole, DateTimeOffset UploadedAt,
    DateTimeOffset? ReplacedAt, Guid? ReplacedById, DateTimeOffset? FileDeletedAt);

public sealed record EvidenceAccessResponse(string DownloadUrl, DateTimeOffset ExpiresAt);

public sealed record UncertainResolutionResponse(Guid Id, string OperationReference, string Justification, List<Guid> EvidenceIds, List<Guid> FeeIds,
    string ProviderStateAtResolution, string ResolvedBy, DateTimeOffset ResolvedAt, DateTimeOffset? FlaggedAt, string? FlagReason);

public sealed record PaymentDiscrepancyResponse(Guid Id, string Kind, string? ProviderPaymentId, decimal? Amount, string Detail, DateTimeOffset DetectedAt,
    string Status);

public sealed record UncertainPaymentItemResponse(Guid FeeId, DateOnly Period, decimal Amount);

/// <summary>Pago online incierto o resuelto, con su evidencia, resolución y discrepancias (SPEC-019).</summary>
public sealed record UncertainPaymentResponse(Guid CheckoutId, Guid ClubId, Guid DisciplineId, string Provider, string Status, string? StatusDetail,
    string ExternalReference, string? ProviderReference, string? ProviderPaymentId, decimal Total, string Currency, DateTimeOffset CreatedAt,
    DateTimeOffset? UncertainSince, DateTimeOffset? UncertainAlertedAt, List<UncertainPaymentItemResponse> Items, List<FinancialEvidenceResponse> Evidence,
    UncertainResolutionResponse? Resolution, List<PaymentDiscrepancyResponse> Discrepancies);

public sealed record ResolveUncertainPaymentRequest(string? Justification, string? OperationReference, List<Guid>? EvidenceIds);

public sealed record EvidenceRetentionResponse(int Years, string Reason, string SetBy, DateTimeOffset? SetAt);

public sealed record EvidenceRetentionStatusResponse(EvidenceRetentionResponse Current, List<EvidenceRetentionResponse> History);

public sealed record SetEvidenceRetentionRequest(int Years, string? Reason);
