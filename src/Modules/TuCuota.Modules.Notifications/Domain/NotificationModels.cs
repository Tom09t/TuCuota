namespace TuCuota.Modules.Notifications.Domain;

public enum NotificationCriticality
{
    /// <summary>No puede desactivarse: sin ella el responsable no accede.</summary>
    Critical,
    /// <summary>Informativa: el responsable puede desactivarla.</summary>
    Informative,
}

public sealed record NotificationType(string Code, string Label, NotificationCriticality Criticality)
{
    public bool CanBeDisabled => Criticality != NotificationCriticality.Critical;
}

/// <summary>Catálogo inicial aprobado (D7, 2026-12-03). Sólo correo durante el piloto (D3).</summary>
public static class NotificationCatalog
{
    public static readonly NotificationType GuardianAccessCode = new("guardian.access-code", "Código de acceso al portal", NotificationCriticality.Critical);
    public static readonly NotificationType ExternalPaymentRegistered = new("payment.external.registered", "Pago registrado por el club", NotificationCriticality.Informative);
    /// <summary>R6.2: aviso del pago online aprobado, informativo como el del pago externo (D7).</summary>
    public static readonly NotificationType OnlinePaymentApproved = new("payment.online.approved", "Pago online aprobado", NotificationCriticality.Informative);
    public static readonly IReadOnlyList<NotificationType> All = [GuardianAccessCode, ExternalPaymentRegistered, OnlinePaymentApproved];
    public static NotificationType? Find(string code) => All.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.Ordinal));
}

public static class NotificationDeliveryStatuses
{
    public const string Delivered = "Delivered";
    public const string NotDelivered = "NotDelivered";
    public const string SkippedByPreference = "SkippedByPreference";
}

/// <summary>Registro de cada intento de entrega. Nunca guarda el contenido: un OTP no queda persistido en claro.</summary>
public sealed class NotificationDelivery
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required string Type { get; init; }
    public required Guid RecipientId { get; init; }
    public required string RecipientMasked { get; init; }
    public required string Channel { get; init; }
    public required string Status { get; init; }
    public string? RelatedResourceId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}

/// <summary>Preferencia del responsable para un tipo informativo. Sin fila, el tipo está activo.</summary>
public sealed class NotificationPreference
{
    public required Guid ClubId { get; init; }
    public required Guid RecipientId { get; init; }
    public required string Type { get; init; }
    public required bool Enabled { get; set; }
    public required DateTimeOffset UpdatedAt { get; set; }
}
