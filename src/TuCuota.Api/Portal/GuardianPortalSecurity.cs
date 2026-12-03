using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace TuCuota.Api.Portal;

/// <summary>Primitivas criptográficas del portal: HMAC de códigos y DNI, generación de OTP y enmascarado de correos.</summary>
public sealed partial class GuardianPortalSecurity
{
    private static readonly string[] SyntheticDomains = ["gmail.com", "hotmail.com", "yahoo.com.ar", "outlook.com"];
    private readonly byte[] _key;

    public GuardianPortalSecurity(IConfiguration configuration, ILogger<GuardianPortalSecurity> logger)
    {
        var configured = configuration["TuCuota:Portal:SecretKey"];
        if (!string.IsNullOrWhiteSpace(configured)) _key = Convert.FromBase64String(configured);
        else
        {
            // Sin clave configurada, cada proceso usa una clave efímera: los códigos pendientes no sobreviven a un reinicio.
            _key = RandomNumberGenerator.GetBytes(32);
            LogEphemeralKey(logger);
        }
        if (_key.Length < 32) throw new InvalidOperationException("TuCuota:Portal:SecretKey must have at least 32 bytes.");
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "TuCuota:Portal:SecretKey is not configured; using an ephemeral key for guardian OTP hashing.")]
    private static partial void LogEphemeralKey(ILogger logger);

    public string Hash(params string[] parts) =>
        Convert.ToHexString(HMACSHA256.HashData(_key, Encoding.UTF8.GetBytes(string.Join('\u001f', parts)))).ToLowerInvariant();

    public static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);

    public bool CodeMatches(Guid challengeId, string code, string expectedHash) =>
        CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Hash("otp", challengeId.ToString("N"), code)), Encoding.ASCII.GetBytes(expectedHash));

    public string CodeHash(Guid challengeId, string code) => Hash("otp", challengeId.ToString("N"), code);

    public static string Mask(string email)
    {
        var at = email.IndexOf('@', StringComparison.Ordinal);
        if (at <= 0) return "***";
        return $"{email[0]}***{email[at..]}";
    }

    /// <summary>Destino ficticio estable para un DNI sin contactos: la respuesta no revela si el DNI existe (AC-016-01).</summary>
    public (string Id, string Masked) SyntheticDestination(Guid clubId, string dni)
    {
        var seed = Hash("synthetic", clubId.ToString("N"), dni);
        var letter = (char)('a' + Convert.ToInt32(seed[..2], 16) % 26);
        var domain = SyntheticDomains[Convert.ToInt32(seed[2..4], 16) % SyntheticDomains.Length];
        return (seed[..32], $"{letter}***@{domain}");
    }

    public string DestinationId(Guid clubId, string dni, Guid guardianId) => Hash("destination", clubId.ToString("N"), dni, guardianId.ToString("N"))[..32];
}

/// <summary>Correo saliente hacia un responsable. <c>Code</c> sólo viaja en memoria para el buzón de prueba; nunca se persiste.</summary>
public sealed record OutboundEmail(DateTimeOffset SentAt, Guid ClubId, string Type, string To, string ClubName, string Subject, string Body, string? Code = null);

/// <summary>Canal de correo. Se invoca después del commit; nunca dentro de una transacción de base (ADR-0010).</summary>
public interface IEmailDelivery
{
    string Channel { get; }
    /// <returns><c>true</c> si el mensaje quedó entregado al canal.</returns>
    Task<bool> DeliverAsync(OutboundEmail message, CancellationToken cancellationToken);
}

/// <summary>
/// Buzón de prueba en memoria aprobado para el piloto (D3): sólo existe en procesos que lo habilitan explícitamente.
/// El envío real por correo se integra antes de Producción.
/// </summary>
public sealed class TestEmailMailbox : IEmailDelivery
{
    private const int Capacity = 200;
    private readonly ConcurrentQueue<OutboundEmail> _messages = new();
    public string Channel => "test-mailbox";

    public Task<bool> DeliverAsync(OutboundEmail message, CancellationToken cancellationToken)
    {
        _messages.Enqueue(message);
        while (_messages.Count > Capacity && _messages.TryDequeue(out _)) { }
        return Task.FromResult(true);
    }

    public IReadOnlyList<OutboundEmail> Messages => _messages.Reverse().ToList();
}

/// <summary>Sin canal configurado no se entrega nada: falla cerrado y lo deja registrado.</summary>
public sealed partial class UnconfiguredEmailDelivery(ILogger<UnconfiguredEmailDelivery> logger) : IEmailDelivery
{
    public string Channel => "unconfigured";

    public Task<bool> DeliverAsync(OutboundEmail message, CancellationToken cancellationToken)
    {
        LogNotDelivered(logger, message.Type);
        return Task.FromResult(false);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Email delivery channel is not configured; {Type} was not delivered.")]
    private static partial void LogNotDelivered(ILogger logger, string type);
}
