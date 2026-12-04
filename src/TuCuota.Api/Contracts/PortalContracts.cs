namespace TuCuota.Api.Contracts;

// R5.2 — Vínculos responsable–jugador (administración).
public sealed record CreateGuardianLinkRequest(Guid EnrollmentId, string GuardianFullName, string GuardianEmail);
public sealed record RevokeGuardianLinkRequest(string Reason);
public sealed record GuardianLinkResponse(Guid Id, Guid DisciplineId, Guid EnrollmentId, string PlayerName, Guid GuardianId,
    string GuardianFullName, string GuardianEmail, bool GuardianEmailVerified, DateTimeOffset CreatedAt, DateTimeOffset? RevokedAt,
    string? RevocationReason);

// R5.3 — Portal del responsable.
public sealed record PortalAccessStartRequest(string ClubSlug, string Dni);
public sealed record PortalDestinationResponse(string Id, string MaskedEmail);
public sealed record PortalAccessStartResponse(IReadOnlyList<PortalDestinationResponse> Destinations);
public sealed record PortalCodeRequest(string ClubSlug, string Dni, string DestinationId);
public sealed record PortalCodeResponse(Guid ChallengeId, int CodeLifetimeSeconds, int ResendAfterSeconds);
public sealed record PortalVerifyRequest(string ClubSlug, Guid ChallengeId, string Code);
public sealed record PortalMeResponse(Guid GuardianId, string FullName, string MaskedEmail, Guid ClubId, string ClubName, string ClubSlug,
    DateTimeOffset SessionExpiresAt);
public sealed record PortalFeeResponse(Guid FeeId, DateOnly Period, DateOnly DueDate, decimal Amount, decimal LateCharge,
    decimal TotalDue, string Status, DateTimeOffset? PaidAt);
public sealed record PortalPlayerResponse(Guid EnrollmentId, string PlayerName, Guid DisciplineId, string DisciplineName,
    string CategoryName, decimal TotalDue, IReadOnlyList<PortalFeeResponse> Fees, string Dni);
public sealed record PortalFeesResponse(DateOnly AsOf, string Currency, decimal TotalDue, IReadOnlyList<PortalPlayerResponse> Players);
public sealed record PortalPaymentPreviewRequest(IReadOnlyList<Guid> FeeIds);
public sealed record PortalPaymentPreviewItemResponse(Guid FeeId, Guid EnrollmentId, string PlayerName, string DisciplineName,
    DateOnly Period, DateOnly DueDate, decimal Amount, decimal LateCharge, decimal TotalDue, decimal ServiceCharge, decimal OnlineTotal);
/// <summary>
/// <c>Total</c> es la deuda seleccionada. <c>OnlineTotal</c> = <c>Total</c> + <c>ServiceCharge</c> (5%, E2) y sólo aplica al pago online;
/// se paga online por disciplina (<c>SingleDiscipline</c>).
/// </summary>
public sealed record PortalPaymentPreviewResponse(DateOnly AsOf, string Currency, IReadOnlyList<PortalPaymentPreviewItemResponse> Items,
    decimal Total, bool OnlinePaymentAvailable, string Notice, decimal ServiceChargeRate, decimal ServiceCharge, decimal OnlineTotal, bool SingleDiscipline);
public sealed record GuardianMailboxMessageResponse(DateTimeOffset SentAt, string Type, string To, string ClubName, string Subject, string Body, string? Code);
public sealed record PortalNotificationPreferenceResponse(string Type, string Label, bool Critical, bool Enabled);
public sealed record UpdatePortalNotificationPreferenceRequest(string Type, bool Enabled);

// CON-030 — Perfil del pagador: "Mis facturas" lista los pagos confirmados que cancelaron cuotas de sus jugadores.
public sealed record PortalReceiptItemResponse(Guid FeeId, string PlayerName, string DisciplineName, DateOnly Period, decimal FeeAmount,
    decimal LateCharge, decimal Amount);
/// <summary>
/// Comprobante de pago (no es factura fiscal). <c>FeesTotal</c> suma sólo las cuotas de jugadores vinculados al pagador;
/// <c>ServiceCharge</c> es el cargo del pago online que hizo el propio pagador (0 en pagos externos).
/// </summary>
public sealed record PortalReceiptResponse(Guid PaymentId, string Number, DateOnly PaidOn, string Origin, string Method, string Currency,
    decimal FeesTotal, decimal ServiceCharge, decimal Total, IReadOnlyList<PortalReceiptItemResponse> Items);
