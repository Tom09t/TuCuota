namespace TuCuota.Modules.Payments.Domain;

/// <summary>Tipos de evidencia externa aceptados para una resolución excepcional (E9, aprobada el 2026-12-03).</summary>
public static class EvidenceKinds
{
    /// <summary>Respuesta escrita del soporte del proveedor sobre la operación.</summary>
    public const string ProviderSupportResponse = "ProviderSupportResponse";
    /// <summary>Reporte de actividad de la cuenta receptora que identifica la operación.</summary>
    public const string AccountActivityReport = "AccountActivityReport";
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { ProviderSupportResponse, AccountActivityReport };
}

/// <summary>Formatos y límites de archivo (E10).</summary>
public static class EvidencePolicy
{
    public const int MaxBytes = 10 * 1024 * 1024;
    public const int DefaultRetentionYears = 10;
    /// <summary>Mínimo asumido por el art. 328 del CCyCN, a confirmar con asesoramiento legal: la configuración no baja de este valor.</summary>
    public const int MinRetentionYears = 10;
    public const int MaxRetentionYears = 30;
    public static readonly TimeSpan AccessLifetime = TimeSpan.FromMinutes(5);
    public const int DefaultUncertainAlertHours = 48;

    /// <summary>Detecta el tipo real por su firma; nunca confía en el nombre ni en el tipo declarado por el cliente.</summary>
    public static string? DetectContentType(ReadOnlySpan<byte> content)
    {
        if (content.StartsWith("%PDF-"u8)) return "application/pdf";
        if (content.StartsWith(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A })) return "image/png";
        if (content.StartsWith(new byte[] { 0xFF, 0xD8, 0xFF })) return "image/jpeg";
        return null;
    }
}

/// <summary>
/// Evidencia financiera de una operación online (SPEC-020). El contenido se guarda cifrado fuera de la base y nunca se sobrescribe: una
/// corrección es una versión nueva que reemplaza a la anterior, que sigue disponible mientras deba conservarse.
/// </summary>
public sealed class FinancialEvidence
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid CheckoutId { get; init; }
    /// <summary>Primera versión de la cadena; para la original es su propio Id.</summary>
    public required Guid RootId { get; init; }
    public Guid? PreviousVersionId { get; init; }
    public required int Version { get; init; }
    public required string Kind { get; init; }
    public required string FileName { get; init; }
    public required string ContentType { get; init; }
    public required long SizeBytes { get; init; }
    public required string Sha256 { get; init; }
    public required string StorageKey { get; init; }
    /// <summary>Clave de datos AES-256 del archivo, protegida con la clave de la aplicación.</summary>
    public required string WrappedKey { get; init; }
    public string? CorrectionReason { get; init; }
    public required string UploadedBy { get; init; }
    public required string UploadedByRole { get; init; }
    public required DateTimeOffset UploadedAt { get; init; }
    public DateTimeOffset? ReplacedAt { get; set; }
    public Guid? ReplacedById { get; set; }
    /// <summary>Eliminación del archivo por retención: la fila, la operación, la resolución y la auditoría se conservan.</summary>
    public DateTimeOffset? FileDeletedAt { get; set; }
}

/// <summary>Acceso temporal a una evidencia: sólo para quien lo pidió, vence a los 5 minutos y cada uso revalida permisos (E10).</summary>
public sealed class EvidenceAccessGrant
{
    public required Guid Id { get; init; }
    public required string TokenHash { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid EvidenceId { get; init; }
    public required string ActorId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public int Downloads { get; set; }
}

/// <summary>Resolución excepcional de un pago incierto como impago (SPEC-019). Inmutable salvo la marca de revisión.</summary>
public sealed class UncertainResolution
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid CheckoutId { get; init; }
    public required string Provider { get; init; }
    public required string OperationReference { get; init; }
    public required string Justification { get; init; }
    public required Guid[] EvidenceIds { get; init; }
    public required Guid[] FeeIds { get; init; }
    /// <summary>Lo que respondió la pasarela al consultarla justo antes de resolver.</summary>
    public required string ProviderStateAtResolution { get; init; }
    public required string ResolvedBy { get; init; }
    public string? SessionId { get; init; }
    public required DateTimeOffset ResolvedAt { get; init; }
    /// <summary>Una corrección de su evidencia o un resultado tardío la señalan para revisión sin cambiarla (AC-020-13/14).</summary>
    public DateTimeOffset? FlaggedAt { get; set; }
    public string? FlagReason { get; set; }
}

public static class DiscrepancyKinds
{
    /// <summary>Llegó una aprobación oficial de un checkout liberado excepcionalmente (AC-019-16).</summary>
    public const string ApprovedAfterRelease = "ApprovedAfterRelease";
    public static readonly IReadOnlySet<string> All = new HashSet<string>(StringComparer.Ordinal) { ApprovedAfterRelease };
}

/// <summary>Discrepancia para revisión: nunca imputa ni cambia pagos por sí misma. Sus estados de revisión llegan con R6.7 (E11).</summary>
public sealed class PaymentDiscrepancy
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid CheckoutId { get; init; }
    public required string Kind { get; init; }
    public string? ProviderPaymentId { get; init; }
    public decimal? Amount { get; init; }
    public required string Detail { get; init; }
    public required DateTimeOffset DetectedAt { get; init; }
    public required string Status { get; init; }
}

/// <summary>Período global de conservación de evidencia en años (SPEC-020). Sólo inserción: la historia es la auditoría.</summary>
public sealed class EvidenceRetentionSetting
{
    public required Guid Id { get; init; }
    public required int Years { get; init; }
    public required string Reason { get; init; }
    public required string SetBy { get; init; }
    public required DateTimeOffset SetAt { get; init; }

    public static EvidenceRetentionSetting Default() => new()
    {
        Id = Guid.Empty, Years = EvidencePolicy.DefaultRetentionYears, Reason = "default", SetBy = "system", SetAt = DateTimeOffset.MinValue,
    };
}
