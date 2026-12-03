namespace TuCuota.Modules.Payments.Domain;

public static class PaymentOrigins
{
    public const string External = "External";
    public const string Gateway = "Gateway";
}

public static class ExternalPaymentMethods
{
    public const string Cash = "Cash";
    public const string BankTransfer = "BankTransfer";
    public const string Other = "Other";
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { Cash, BankTransfer, Other };
}

public static class PaymentStatuses
{
    public const string Confirmed = "Confirmed";
}

/// <summary>Pago registrado por un administrador fuera de la pasarela (SPEC-004). Siempre cancela cuotas completas.</summary>
public sealed class Payment
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required string Origin { get; init; }
    public required string Method { get; init; }
    public string? MethodDetail { get; init; }
    public required DateOnly PaidOn { get; init; }
    public required decimal Amount { get; init; }
    public required string Currency { get; init; }
    public required string Status { get; init; }
    public required string RegisteredBy { get; init; }
    public required string RegisteredByRole { get; init; }
    public required DateTimeOffset RegisteredAt { get; init; }
    public required string IdempotencyKey { get; init; }
    public required string RequestHash { get; init; }
    public string? Notes { get; init; }
}

/// <summary>Imputación de un pago a una cuota completa. Cada cuota conserva su identidad (AC-004-02).</summary>
public sealed class PaymentAllocation
{
    public required Guid Id { get; init; }
    public required Guid PaymentId { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid FeeId { get; init; }
    public required Guid EnrollmentId { get; init; }
    public required DateOnly Period { get; init; }
    /// <summary>Importe de la cuota (deportivo, con beneficio) imputado.</summary>
    public required decimal FeeAmount { get; init; }
    /// <summary>Recargo por mora efectivamente cobrado a la fecha de pago.</summary>
    public required decimal LateCharge { get; init; }
    /// <summary>Total imputado: <c>FeeAmount</c> + <c>LateCharge</c>.</summary>
    public required decimal Amount { get; init; }
    public required string Currency { get; init; }
}

/// <summary>
/// Reversión controlada de un pago externo mal registrado (D4, aprobada 2026-12-03). No modifica el pago ni sus imputaciones:
/// se registra aparte y las cuotas vuelven a pendientes en Billing dentro de la misma transacción.
/// </summary>
public sealed class PaymentReversal
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid PaymentId { get; init; }
    public required string Reason { get; init; }
    public required string ReversedBy { get; init; }
    public required string ReversedByRole { get; init; }
    public required DateTimeOffset ReversedAt { get; init; }
}

public sealed class PaymentsAuditEvent
{
    public required Guid AuditId { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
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
