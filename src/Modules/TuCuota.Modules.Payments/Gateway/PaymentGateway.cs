using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using TuCuota.Modules.Payments.Domain;

namespace TuCuota.Modules.Payments.Gateway;

public sealed record GatewayCheckoutItem(Guid FeeId, string Title, decimal Amount);

/// <summary>Pedido de sesión de pago. <c>ExternalReference</c> es el identificador del checkout y vuelve en cada consulta.</summary>
public sealed record GatewayCheckoutRequest(Guid CheckoutId, Guid ClubId, Guid DisciplineId, string ExternalReference, string Currency,
    IReadOnlyList<GatewayCheckoutItem> Items, decimal Total, decimal MarketplaceFee, DateTimeOffset ExpiresAt, string IdempotencyKey, string ReturnUrl);

public sealed record GatewayCheckoutSession(string ProviderReference, string RedirectUrl, DateTimeOffset ExpiresAt);

/// <summary>Resultado autoritativo de la pasarela para una sesión.</summary>
public enum GatewayPaymentState
{
    /// <summary>Sin pago concluido y la sesión todavía admite pagar.</summary>
    Open,
    /// <summary>Hay un pago en proceso (por ejemplo, pendiente de acreditación).</summary>
    InProcess,
    Approved,
    Rejected,
    /// <summary>La sesión venció en el proveedor y no existe pago aprobado.</summary>
    Expired,
    Cancelled,
}

public sealed record GatewayCheckoutStatus(GatewayPaymentState State, string? ProviderPaymentId, decimal? PaidAmount, string? Currency,
    DateTimeOffset? ConfirmedAt, string? Detail);

/// <summary>Error de la pasarela que no permite concluir el resultado. Nunca se interpreta como rechazo.</summary>
public sealed class GatewayUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Puerto propio hacia la pasarela (ADR-0002, R6). Ninguna regla de negocio depende del proveedor concreto: Checkout Pro de Mercado Pago
/// (E1) se implementa como adaptador en R6.4.
/// </summary>
public interface IPaymentGateway
{
    string Provider { get; }
    Task<GatewayCheckoutSession> CreateCheckoutAsync(GatewayCheckoutRequest request, CancellationToken cancellationToken);
    Task<GatewayCheckoutStatus> GetCheckoutStatusAsync(string providerReference, CancellationToken cancellationToken);

    /// <summary>
    /// Consulta autoritativa de un pago notificado por webhook: devuelve la referencia externa con la que se creó la sesión, o
    /// <c>null</c> si el pago no existe o no pertenece a TuCuota. Nunca se confía en el cuerpo del webhook.
    /// </summary>
    Task<string?> FindExternalReferenceByPaymentAsync(string providerPaymentId, CancellationToken cancellationToken);
}

/// <summary>
/// Firma de notificaciones con el esquema de Mercado Pago: encabezado <c>x-signature: ts=…,v1=…</c>, donde <c>v1</c> es
/// HMAC-SHA256 en hexadecimal del manifiesto <c>id:{data.id};request-id:{x-request-id};ts:{ts};</c>. El manifiesto exacto se
/// vuelve a verificar contra el sandbox en R6.4.
/// </summary>
public static class WebhookSignature
{
    public static string Manifest(string dataId, string requestId, string ts) =>
        $"id:{(dataId.All(char.IsAsciiLetterOrDigit) ? dataId.ToLowerInvariant() : dataId)};request-id:{requestId};ts:{ts};";

    public static string Sign(string secret, string dataId, string requestId, string ts) =>
        $"ts={ts},v1={Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(Manifest(dataId, requestId, ts)))).ToLowerInvariant()}";

    public static bool Verify(string secret, string? header, string? requestId, string? dataId)
    {
        if (string.IsNullOrEmpty(secret) || string.IsNullOrWhiteSpace(header) || string.IsNullOrWhiteSpace(requestId) || string.IsNullOrWhiteSpace(dataId))
            return false;
        string? ts = null, v1 = null;
        foreach (var part in header.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var pair = part.Split('=', 2);
            if (pair.Length != 2) continue;
            if (pair[0] == "ts") ts = pair[1]; else if (pair[0] == "v1") v1 = pair[1];
        }
        if (ts is null || v1 is null || !long.TryParse(ts, NumberStyles.None, CultureInfo.InvariantCulture, out _)) return false;
        var expected = Encoding.ASCII.GetBytes(Sign(secret, dataId, requestId, ts)[(ts.Length + 7)..]);
        return CryptographicOperations.FixedTimeEquals(expected, Encoding.ASCII.GetBytes(v1.ToLowerInvariant()));
    }
}

/// <summary>Notificación que la pasarela envía a TuCuota (forma de Mercado Pago).</summary>
public sealed record GatewayNotification(string NotificationId, string Type, string Action, string DataId, string RequestId, string Signature);

/// <summary>
/// Simulador determinístico en memoria. Permite reproducir aprobaciones, rechazos, cancelaciones, vencimientos, importes distintos e
/// indisponibilidad sin red ni credenciales. Nunca debe registrarse fuera de Desarrollo o pruebas.
/// </summary>
public sealed class SimulatedPaymentGateway(TimeProvider clock) : IPaymentGateway
{
    private readonly ConcurrentDictionary<string, SimulatedCheckout> _sessions = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, GatewayCheckoutSession> _byIdempotencyKey = new(StringComparer.Ordinal);

    public string Provider => GatewayProviders.Simulator;
    public string BaseUrl { get; set; } = "/simulador-pago";

    /// <summary>Cuando es verdadero, cada llamada falla como si la pasarela no respondiera.</summary>
    public bool Unavailable { get; set; }

    public Task<GatewayCheckoutSession> CreateCheckoutAsync(GatewayCheckoutRequest request, CancellationToken cancellationToken)
    {
        if (Unavailable) throw new GatewayUnavailableException("simulated gateway unavailable");
        var session = _byIdempotencyKey.GetOrAdd(request.IdempotencyKey, _ =>
        {
            var reference = "sim-" + Guid.NewGuid().ToString("N");
            _sessions[reference] = new SimulatedCheckout(request);
            return new GatewayCheckoutSession(reference, $"{BaseUrl}/{reference}", request.ExpiresAt);
        });
        return Task.FromResult(session);
    }

    public Task<GatewayCheckoutStatus> GetCheckoutStatusAsync(string providerReference, CancellationToken cancellationToken)
    {
        if (Unavailable) throw new GatewayUnavailableException("simulated gateway unavailable");
        if (!_sessions.TryGetValue(providerReference, out var session)) throw new GatewayUnavailableException("unknown simulated session");
        lock (session)
        {
            if (session.State is GatewayPaymentState.Open && clock.GetUtcNow() >= session.Request.ExpiresAt)
                session.State = GatewayPaymentState.Expired;
            return Task.FromResult(new GatewayCheckoutStatus(session.State, session.PaymentId, session.PaidAmount, session.Request.Currency,
                session.ConfirmedAt, session.Detail));
        }
    }

    public Task<string?> FindExternalReferenceByPaymentAsync(string providerPaymentId, CancellationToken cancellationToken)
    {
        if (Unavailable) throw new GatewayUnavailableException("simulated gateway unavailable");
        var session = _sessions.Values.FirstOrDefault(x => x.PaymentId == providerPaymentId);
        return Task.FromResult(session?.Request.ExternalReference);
    }

    /// <summary>Secreto con el que el simulador firma sus notificaciones (en Mercado Pago lo genera "Tus integraciones").</summary>
    public string WebhookSecret { get; set; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    /// <summary>Arma la notificación firmada que la pasarela enviaría tras un cambio de estado del pago.</summary>
    public GatewayNotification? BuildNotification(string providerReference)
    {
        if (!_sessions.TryGetValue(providerReference, out var session) || session.PaymentId is null) return null;
        var requestId = Guid.NewGuid().ToString();
        var ts = clock.GetUtcNow().ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        return new GatewayNotification(Guid.NewGuid().ToString("N"), "payment", "payment.updated", session.PaymentId, requestId,
            WebhookSignature.Sign(WebhookSecret, session.PaymentId, requestId, ts));
    }

    public SimulatedCheckoutView? Find(string providerReference) =>
        _sessions.TryGetValue(providerReference, out var s) ? new SimulatedCheckoutView(providerReference, s.Request, s.State) : null;

    /// <summary>Simula el resultado que elige el pagador. <paramref name="paidAmount"/> permite reproducir un importe distinto.</summary>
    public bool Resolve(string providerReference, GatewayPaymentState state, decimal? paidAmount = null)
    {
        if (!_sessions.TryGetValue(providerReference, out var session)) return false;
        lock (session)
        {
            if (session.State is not (GatewayPaymentState.Open or GatewayPaymentState.InProcess)) return false;
            if (state is GatewayPaymentState.Open) return false;
            if (state is GatewayPaymentState.Approved or GatewayPaymentState.InProcess && clock.GetUtcNow() >= session.Request.ExpiresAt) return false;
            session.State = state;
            if (state is GatewayPaymentState.Approved or GatewayPaymentState.InProcess or GatewayPaymentState.Rejected)
            {
                session.PaymentId ??= "simpay-" + Guid.NewGuid().ToString("N")[..12];
                session.PaidAmount = state == GatewayPaymentState.Approved ? paidAmount ?? session.Request.Total : null;
            }
            if (state == GatewayPaymentState.Approved) session.ConfirmedAt = clock.GetUtcNow();
            session.Detail = state.ToString().ToLowerInvariant();
            return true;
        }
    }

    private sealed class SimulatedCheckout(GatewayCheckoutRequest request)
    {
        public GatewayCheckoutRequest Request { get; } = request;
        public GatewayPaymentState State { get; set; } = GatewayPaymentState.Open;
        public string? PaymentId { get; set; }
        public decimal? PaidAmount { get; set; }
        public DateTimeOffset? ConfirmedAt { get; set; }
        public string? Detail { get; set; }
    }
}

public sealed record SimulatedCheckoutView(string ProviderReference, GatewayCheckoutRequest Request, GatewayPaymentState State);
