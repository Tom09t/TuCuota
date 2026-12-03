namespace TuCuota.Modules.Access.Guardians;

/// <summary>Identidad del responsable de pago dentro de un club (SPEC-016). Independiente de las cuentas administrativas.</summary>
public sealed class Guardian
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required string FullName { get; set; }
    public required string Email { get; set; }
    public required string NormalizedEmail { get; set; }
    /// <summary>Se completa con el primer OTP verificado (D2). Antes de eso el portal no muestra datos.</summary>
    public DateTimeOffset? EmailVerifiedAt { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required string CreatedBy { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Desafío OTP. El código sólo se guarda como HMAC; nunca en texto plano.</summary>
public sealed class GuardianOtpChallenge
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid GuardianId { get; init; }
    /// <summary>HMAC del DNI normalizado con el que se pidió el código, para limitar la frecuencia sin guardar el DNI.</summary>
    public required string DniHash { get; init; }
    public required string CodeHash { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public required int FailedAttempts { get; set; }
    public DateTimeOffset? ConsumedAt { get; set; }
    public DateTimeOffset? InvalidatedAt { get; set; }
}

/// <summary>Sesión temporal del portal: expira por inactividad y por duración absoluta; revocable.</summary>
public sealed class GuardianSession
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid GuardianId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset LastSeenAt { get; set; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
}

/// <summary>Parámetros aprobados D1 (2026-12-03).</summary>
public static class GuardianPortalPolicy
{
    public const int CodeDigits = 6;
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(10);
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan ResendCooldown = TimeSpan.FromSeconds(60);
    public const int MaxRequestsPerHour = 5;
    public static readonly TimeSpan IdleTimeout = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan AbsoluteLifetime = TimeSpan.FromHours(8);
}
