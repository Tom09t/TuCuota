using System.Collections.Concurrent;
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
}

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
