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

/// <summary>R6.7 — Tipos de incidente notificable implementados (SPEC-014: sólo eventos existentes).</summary>
public static class IncidentTypes
{
    /// <summary>Diferencias de conciliación pendientes que superaron el plazo global (SPEC-010).</summary>
    public const string ReconciliationOverdue = "reconciliation.difference.overdue";
    /// <summary>La conciliación automática no pudo consultar la pasarela (AC-010-07).</summary>
    public const string ReconciliationFailed = "reconciliation.run.failed";
    /// <summary>R6.5: la cuenta receptora quedó suspendida o bloqueada para cobrar.</summary>
    public const string ConnectionUnavailable = "payment.connection.unavailable";
    public static readonly IReadOnlyList<string> All = [ReconciliationOverdue, ReconciliationFailed, ConnectionUnavailable];
}

public static class IncidentStatuses
{
    public const string Open = "Open";
    public const string Resolved = "Resolved";
}

/// <summary>Quién declaró resuelto un incidente (E13).</summary>
public static class IncidentResolutionSources
{
    /// <summary>Recuperación automática verificada: la condición que lo originó ya no existe.</summary>
    public const string Automatic = "Automatic";
    public const string Superadministrator = "Superadministrator";
}

/// <summary>
/// R6.7 — Incidente agrupado (SPEC-014, E13): mismo tipo + disciplina + proveedor mientras esté abierto. Nuevas ocurrencias lo actualizan;
/// nunca modifica pagos ni conciliaciones.
/// </summary>
public sealed class Incident
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required string Provider { get; init; }
    public required string Type { get; init; }
    public required string Status { get; set; }
    public required string Title { get; set; }
    public required string Detail { get; set; }
    public required int Occurrences { get; set; }
    public required DateTimeOffset OpenedAt { get; init; }
    public required DateTimeOffset LastOccurredAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
    public string? ResolvedBy { get; set; }
    public string? ResolutionSource { get; set; }
    public string? ResolutionNote { get; set; }
    public long Version { get; set; }
}

/// <summary>
/// Notificación interna (sin correo, AC-010-03): como máximo una por incidente y destinatario. Lectura y resolución son independientes
/// (AC-014-11).
/// </summary>
public sealed class InternalNotification
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid IncidentId { get; init; }
    public required Guid RecipientId { get; init; }
    public required string RecipientRole { get; init; }
    public required string Type { get; init; }
    public required string Title { get; set; }
    public required string Detail { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? ReadAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
}
