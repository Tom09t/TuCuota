using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using TuCuota.Modules.Payments.Domain;

namespace TuCuota.Modules.Payments.Gateway;

public sealed record GatewayCheckoutItem(Guid FeeId, string Title, decimal Amount);

/// <summary>Pedido de sesión de pago. <c>ExternalReference</c> es el identificador del checkout y vuelve en cada consulta.</summary>
/// <remarks><c>SellerAccessToken</c> es el token de la cuenta receptora de la disciplina (R6.3): el cobro se acredita en esa cuenta y el
/// cargo de servicio (<c>MarketplaceFee</c>) en la de TuCuota.</remarks>
/// <remarks><c>Channel</c> = <see cref="CheckoutChannels.Qr"/> pide un QR dinámico de un solo uso para la caja <c>QrPosExternalId</c>.</remarks>
public sealed record GatewayCheckoutRequest(Guid CheckoutId, Guid ClubId, Guid DisciplineId, string ExternalReference, string Currency,
    IReadOnlyList<GatewayCheckoutItem> Items, decimal Total, decimal MarketplaceFee, DateTimeOffset ExpiresAt, string IdempotencyKey, string ReturnUrl,
    string SellerAccessToken, string Channel = CheckoutChannels.Redirect, string? QrPosExternalId = null);

/// <summary>
/// Alta de sucursal y caja en la cuenta receptora para cobrar con QR. Mercado Pago exige el domicilio real de la sucursal (impuestos).
/// <c>ExternalStoreId</c> y <c>ExternalPosId</c> son identificadores propios, estables por conexión, que hacen idempotente el alta.
/// </summary>
public sealed record GatewayQrPointOfSaleRequest(string SellerAccessToken, string SellerAccountId, string Name, string ExternalStoreId, string ExternalPosId,
    string StreetName, string StreetNumber, string CityName, string StateName, decimal? Latitude, decimal? Longitude, string IdempotencyKey);

public sealed record GatewayQrPointOfSale(string StoreId, string PosExternalId);

/// <summary>Credenciales de la cuenta receptora obtenidas por OAuth. Nunca salen del backend ni se guardan sin cifrar.</summary>
public sealed record GatewaySellerCredentials(string AccessToken, string? RefreshToken, DateTimeOffset ExpiresAt, string SellerAccountId)
{
    public override string ToString() => $"GatewaySellerCredentials {{ SellerAccountId = {SellerAccountId}, ExpiresAt = {ExpiresAt:O} }}";
}

/// <summary>Datos de la cuenta que devuelve la consulta de verificación de titularidad (E5).</summary>
public sealed record GatewaySellerAccount(string SellerAccountId, string Label);

/// <summary>R6.5 — Resultado de verificar una cuenta receptora sin cobrar (SPEC-018). <c>Reason</c> explica por qué no puede cobrar.</summary>
public sealed record GatewaySellerCheck(bool CanCollect, string? Reason);

/// <summary>Sesión abierta en la pasarela. <c>QrData</c> sólo existe en el canal QR: es el contenido a mostrar como código.</summary>
public sealed record GatewayCheckoutSession(string ProviderReference, string RedirectUrl, DateTimeOffset ExpiresAt, string? QrData = null);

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

/// <summary>R6.7 — Situación de la liquidación de un cobro aprobado, independiente de su estado de pago (SPEC-009).</summary>
public enum GatewaySettlementState
{
    /// <summary>La pasarela no informa un cobro para la referencia (operación faltante).</summary>
    NotFound,
    /// <summary>Cobro aprobado cuyo dinero todavía no se liberó a la cuenta receptora.</summary>
    Pending,
    /// <summary>Dinero liberado a la cuenta receptora.</summary>
    Released,
    /// <summary>Cobro devuelto o contracargado después de aprobarse.</summary>
    Reversed,
}

/// <summary>
/// R6.7 — Liquidación informada por la pasarela. <c>GatewayFee</c> es el costo de la pasarela, <c>PlatformFee</c> el cargo de servicio que recibe
/// TuCuota y <c>NetAmount</c> lo que se acredita a la disciplina. <c>ReleaseDate</c> es la fecha de liberación (prevista o efectiva).
/// </summary>
public sealed record GatewaySettlement(GatewaySettlementState State, string? ProviderPaymentId, decimal? GrossAmount, decimal? GatewayFee,
    decimal? PlatformFee, decimal? NetAmount, DateTimeOffset? ReleaseDate, string? Detail);

/// <summary>Error de la pasarela que no permite concluir el resultado. Nunca se interpreta como rechazo.</summary>
public sealed class GatewayUnavailableException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// La pasarela rechazó la autorización de la cuenta receptora (token inválido, revocado o código OAuth inválido). La conexión deja de
/// estar operativa hasta una nueva vinculación (E6).
/// </summary>
public sealed class GatewayAuthorizationException(string message) : Exception(message);

/// <summary>
/// Puerto propio hacia la pasarela (ADR-0002, R6). Ninguna regla de negocio depende del proveedor concreto: Checkout Pro de Mercado Pago
/// (E1) se implementa como adaptador en R6.4.
/// </summary>
public interface IPaymentGateway
{
    string Provider { get; }
    Task<GatewayCheckoutSession> CreateCheckoutAsync(GatewayCheckoutRequest request, CancellationToken cancellationToken);
    Task<GatewayCheckoutStatus> GetCheckoutStatusAsync(string providerReference, string sellerAccessToken, CancellationToken cancellationToken);

    /// <summary>URL de autorización OAuth de la cuenta receptora (R6.3). <paramref name="state"/> es de un solo uso.</summary>
    string BuildAuthorizationUrl(string state, string redirectUri);

    /// <summary>Canjea el código OAuth. <see cref="GatewayAuthorizationException"/> si el código es inválido, ya usado o de otra redirección.</summary>
    Task<GatewaySellerCredentials> ExchangeAuthorizationCodeAsync(string code, string redirectUri, CancellationToken cancellationToken);

    /// <summary>Renueva el token antes de su vencimiento (E6). <see cref="GatewayAuthorizationException"/> si la cuenta desvinculó la aplicación.</summary>
    Task<GatewaySellerCredentials> RefreshCredentialsAsync(string refreshToken, CancellationToken cancellationToken);

    /// <summary>Consulta de verificación de titularidad (E5): qué cuenta corresponde al token.</summary>
    Task<GatewaySellerAccount> GetSellerAccountAsync(string accessToken, CancellationToken cancellationToken);

    /// <summary>
    /// R6.5 — Verificación periódica sin movimientos financieros: si la cuenta puede cobrar. <see cref="GatewayAuthorizationException"/>
    /// si la autorización fue revocada; <see cref="GatewayUnavailableException"/> si el proveedor no responde (falla temporal).
    /// </summary>
    Task<GatewaySellerCheck> CheckSellerAsync(string accessToken, CancellationToken cancellationToken);

    /// <summary>Tópicos de notificación que el adaptador sabe resolver (<c>payment</c> en el simulador, <c>order</c> en Mercado Pago).</summary>
    IReadOnlySet<string> NotificationTopics { get; }

    /// <summary>
    /// Consulta autoritativa del recurso notificado por webhook: devuelve la referencia externa con la que se creó la sesión, o
    /// <c>null</c> si no existe o no pertenece a TuCuota. Nunca se confía en el cuerpo del webhook.
    /// </summary>
    Task<string?> FindExternalReferenceAsync(string topic, string resourceId, CancellationToken cancellationToken);

    /// <summary>
    /// R6.7 — Consulta la liquidación del cobro creado con <paramref name="externalReference"/>, con el token de la cuenta receptora. Nunca mueve
    /// dinero. <see cref="GatewayUnavailableException"/> si el proveedor no responde: el resultado nunca se presume.
    /// </summary>
    Task<GatewaySettlement> GetSettlementAsync(string externalReference, string sellerAccessToken, CancellationToken cancellationToken);

    /// <summary>
    /// Pago con QR — crea (o reutiliza) la sucursal y la caja en la cuenta receptora. <see cref="GatewayAuthorizationException"/> si el token
    /// no autoriza; <see cref="GatewayUnavailableException"/> si el proveedor no responde o rechaza los datos.
    /// </summary>
    Task<GatewayQrPointOfSale> CreateQrPointOfSaleAsync(GatewayQrPointOfSaleRequest request, CancellationToken cancellationToken);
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
    private readonly ConcurrentDictionary<string, SimulatedSeller> _sellers = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (string Seller, string RedirectUri, DateTimeOffset ExpiresAt)> _codes = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, (string Seller, DateTimeOffset ExpiresAt)> _accessTokens = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, string> _refreshTokens = new(StringComparer.Ordinal);

    /// <summary>Vigencia de los tokens simulados; en Mercado Pago es de 180 días.</summary>
    public TimeSpan TokenLifetime { get; set; } = TimeSpan.FromDays(180);
    public string AuthorizeUrl { get; set; } = "/simulador-pago/autorizar";

    public string Provider => GatewayProviders.Simulator;
    public string BaseUrl { get; set; } = "/simulador-pago";

    /// <summary>Cuando es verdadero, cada llamada falla como si la pasarela no respondiera.</summary>
    public bool Unavailable { get; set; }

    public Task<GatewayCheckoutSession> CreateCheckoutAsync(GatewayCheckoutRequest request, CancellationToken cancellationToken)
    {
        if (Unavailable) throw new GatewayUnavailableException("simulated gateway unavailable");
        var seller = SellerFor(request.SellerAccessToken);
        // La caja se exige por pedido, no contra el registro en memoria: el entorno de prueba reinicia el simulador con cada deploy.
        if (request.Channel == CheckoutChannels.Qr && string.IsNullOrEmpty(request.QrPosExternalId))
            throw new GatewayUnavailableException("simulated_pos_not_found");
        var session = _byIdempotencyKey.GetOrAdd(request.IdempotencyKey, _ =>
        {
            var reference = "sim-" + Guid.NewGuid().ToString("N");
            _sessions[reference] = new SimulatedCheckout(request, seller);
            // El QR simulado lleva la referencia: la página del simulador hace de billetera que lo escanea y paga.
            return new GatewayCheckoutSession(reference, $"{BaseUrl}/{reference}", request.ExpiresAt,
                request.Channel == CheckoutChannels.Qr ? $"{QrPrefix}{reference}" : null);
        });
        return Task.FromResult(session);
    }

    public Task<GatewayCheckoutStatus> GetCheckoutStatusAsync(string providerReference, string sellerAccessToken, CancellationToken cancellationToken)
    {
        if (Unavailable) throw new GatewayUnavailableException("simulated gateway unavailable");
        var seller = SellerFor(sellerAccessToken);
        if (!_sessions.TryGetValue(providerReference, out var session)) throw new GatewayUnavailableException("unknown simulated session");
        // Como en el proveedor real, una sesión sólo se consulta con el token de la cuenta que cobra.
        if (session.Seller != seller) throw new GatewayAuthorizationException("session belongs to another seller");
        lock (session)
        {
            if (session.State is GatewayPaymentState.Open && clock.GetUtcNow() >= session.Request.ExpiresAt)
                session.State = GatewayPaymentState.Expired;
            return Task.FromResult(new GatewayCheckoutStatus(session.State, session.PaymentId, session.PaidAmount, session.Request.Currency,
                session.ConfirmedAt, session.Detail));
        }
    }

    public const string QrPrefix = "TUCUOTA-SIMQR:";
    private readonly ConcurrentDictionary<(string Seller, string PosId), GatewayQrPointOfSaleRequest> _pointsOfSale = new();

    public Task<GatewayQrPointOfSale> CreateQrPointOfSaleAsync(GatewayQrPointOfSaleRequest request, CancellationToken cancellationToken)
    {
        if (Unavailable) throw new GatewayUnavailableException("simulated gateway unavailable");
        var seller = SellerFor(request.SellerAccessToken);
        if (seller != request.SellerAccountId) throw new GatewayAuthorizationException("token belongs to another seller");
        if (string.IsNullOrWhiteSpace(request.StreetName) || string.IsNullOrWhiteSpace(request.CityName) || string.IsNullOrWhiteSpace(request.StateName))
            throw new GatewayUnavailableException("simulated_store_location_invalid");
        _pointsOfSale[(seller, request.ExternalPosId)] = request;
        return Task.FromResult(new GatewayQrPointOfSale("simstore-" + request.ExternalStoreId, request.ExternalPosId));
    }

    /// <summary>Costo de pasarela simulado sobre el importe cobrado (Mercado Pago cobró 4,10% en el sandbox el 2026-12-03).</summary>
    public decimal SettlementFeeRate { get; set; } = 0.041m;
    /// <summary>Días hasta que el dinero se libera a la cuenta receptora.</summary>
    public TimeSpan SettlementDelay { get; set; } = TimeSpan.FromDays(2);

    public Task<GatewaySettlement> GetSettlementAsync(string externalReference, string sellerAccessToken, CancellationToken cancellationToken)
    {
        if (Unavailable) throw new GatewayUnavailableException("simulated gateway unavailable");
        var seller = SellerFor(sellerAccessToken);
        var session = _sessions.Values.FirstOrDefault(x => x.Request.ExternalReference == externalReference && x.Seller == seller);
        if (session is null) return Task.FromResult(new GatewaySettlement(GatewaySettlementState.NotFound, null, null, null, null, null, null, "not_found"));
        lock (session)
        {
            if (session.Settlement is { } forced) return Task.FromResult(forced);
            if (session.State != GatewayPaymentState.Approved || session.ConfirmedAt is null)
                return Task.FromResult(new GatewaySettlement(GatewaySettlementState.NotFound, null, null, null, null, null, null, "not_approved"));
            if (session.PaidAmount is not > 0)
                return Task.FromResult(new GatewaySettlement(GatewaySettlementState.Reversed, session.PaymentId, null, null, null, null, null, session.Detail));
            var gross = session.PaidAmount.Value;
            var fee = Math.Round(gross * SettlementFeeRate, 2, MidpointRounding.AwayFromZero);
            var platform = session.Request.MarketplaceFee;
            var release = session.ConfirmedAt.Value + SettlementDelay;
            var state = clock.GetUtcNow() >= release ? GatewaySettlementState.Released : GatewaySettlementState.Pending;
            return Task.FromResult(new GatewaySettlement(state, session.PaymentId, gross, fee, platform, gross - fee - platform, release,
                state == GatewaySettlementState.Released ? "released" : "pending"));
        }
    }

    /// <summary>Fija la liquidación que informa la pasarela (importes distintos, faltantes, demoras). <c>null</c> vuelve al cálculo normal. Sólo pruebas.</summary>
    public bool ForceSettlement(string providerReference, GatewaySettlement? settlement)
    {
        if (!_sessions.TryGetValue(providerReference, out var session)) return false;
        lock (session) session.Settlement = settlement;
        return true;
    }

    private static readonly HashSet<string> Topics = new(StringComparer.Ordinal) { "payment" };
    public IReadOnlySet<string> NotificationTopics => Topics;

    public Task<string?> FindExternalReferenceAsync(string topic, string resourceId, CancellationToken cancellationToken)
    {
        if (Unavailable) throw new GatewayUnavailableException("simulated gateway unavailable");
        if (topic != "payment") return Task.FromResult<string?>(null);
        var session = _sessions.Values.FirstOrDefault(x => x.PaymentId == resourceId);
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

    /// <summary>
    /// Fija el resultado que informa la pasarela, aunque contradiga el anterior: representa devoluciones, aprobaciones sin importe o resultados
    /// tardíos del proveedor real (SPEC-019). Sólo para pruebas.
    /// </summary>
    public bool ForceResult(string providerReference, GatewayPaymentState state, decimal? paidAmount, string detail)
    {
        if (!_sessions.TryGetValue(providerReference, out var session)) return false;
        lock (session)
        {
            session.State = state; session.PaidAmount = paidAmount; session.Detail = detail;
            session.PaymentId ??= "simpay-" + Guid.NewGuid().ToString("N")[..12];
            if (state == GatewayPaymentState.Approved) session.ConfirmedAt ??= clock.GetUtcNow();
            return true;
        }
    }

    public string BuildAuthorizationUrl(string state, string redirectUri) =>
        $"{AuthorizeUrl}?state={Uri.EscapeDataString(state)}&redirect_uri={Uri.EscapeDataString(redirectUri)}";

    /// <summary>
    /// Simula que la persona inicia sesión en la pasarela con <paramref name="sellerAccountId"/> y autoriza a TuCuota. Devuelve la URL de
    /// retorno con el código OAuth (o con <c>error=access_denied</c> si rechaza).
    /// </summary>
    public string Authorize(string state, string redirectUri, string sellerAccountId, string? label = null, bool deny = false)
    {
        var separator = redirectUri.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        if (deny) return $"{redirectUri}{separator}error=access_denied&state={Uri.EscapeDataString(state)}";
        var seller = _sellers.GetOrAdd(sellerAccountId, id => new SimulatedSeller(id, label ?? $"Cuenta simulada {id}"));
        seller.Revoked = false;
        var code = "simcode-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(12)).ToLowerInvariant();
        _codes[code] = (sellerAccountId, redirectUri, clock.GetUtcNow().AddMinutes(10));
        return $"{redirectUri}{separator}code={code}&state={Uri.EscapeDataString(state)}";
    }

    public Task<GatewaySellerCredentials> ExchangeAuthorizationCodeAsync(string code, string redirectUri, CancellationToken cancellationToken)
    {
        if (Unavailable) throw new GatewayUnavailableException("simulated gateway unavailable");
        if (!_codes.TryRemove(code, out var grant) || grant.RedirectUri != redirectUri || grant.ExpiresAt <= clock.GetUtcNow())
            throw new GatewayAuthorizationException("invalid_grant");
        return Task.FromResult(Issue(grant.Seller));
    }

    public Task<GatewaySellerCredentials> RefreshCredentialsAsync(string refreshToken, CancellationToken cancellationToken)
    {
        if (Unavailable) throw new GatewayUnavailableException("simulated gateway unavailable");
        if (!_refreshTokens.TryRemove(refreshToken, out var seller) || _sellers[seller].Revoked) throw new GatewayAuthorizationException("invalid_grant");
        return Task.FromResult(Issue(seller));
    }

    public Task<GatewaySellerAccount> GetSellerAccountAsync(string accessToken, CancellationToken cancellationToken)
    {
        if (Unavailable) throw new GatewayUnavailableException("simulated gateway unavailable");
        var seller = _sellers[SellerFor(accessToken)];
        return Task.FromResult(new GatewaySellerAccount(seller.Id, seller.Label));
    }

    public Task<GatewaySellerCheck> CheckSellerAsync(string accessToken, CancellationToken cancellationToken)
    {
        if (Unavailable) throw new GatewayUnavailableException("simulated gateway unavailable");
        var seller = _sellers[SellerFor(accessToken)];
        return Task.FromResult(seller.CanCollect ? new GatewaySellerCheck(true, null) : new GatewaySellerCheck(false, "seller_cannot_collect"));
    }

    /// <summary>Simula que la cuenta queda (o deja de estar) inhabilitada para cobrar en la pasarela.</summary>
    public void SetSellerCanCollect(string sellerAccountId, bool canCollect)
    {
        if (_sellers.TryGetValue(sellerAccountId, out var seller)) seller.CanCollect = canCollect;
    }

    /// <summary>Simula que la cuenta receptora desvincula a TuCuota desde la pasarela: todos sus tokens dejan de valer.</summary>
    public void RevokeSeller(string sellerAccountId)
    {
        if (_sellers.TryGetValue(sellerAccountId, out var seller)) seller.Revoked = true;
    }

    private GatewaySellerCredentials Issue(string seller)
    {
        var access = "simtoken-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var refresh = "simrefresh-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();
        var expiresAt = clock.GetUtcNow() + TokenLifetime;
        _accessTokens[access] = (seller, expiresAt);
        _refreshTokens[refresh] = seller;
        return new GatewaySellerCredentials(access, refresh, expiresAt, seller);
    }

    private string SellerFor(string accessToken)
    {
        if (string.IsNullOrEmpty(accessToken) || !_accessTokens.TryGetValue(accessToken, out var token) || token.ExpiresAt <= clock.GetUtcNow()
            || _sellers[token.Seller].Revoked)
            throw new GatewayAuthorizationException("invalid_token");
        return token.Seller;
    }

    private sealed class SimulatedSeller(string id, string label)
    {
        public string Id { get; } = id;
        public string Label { get; } = label;
        public bool Revoked { get; set; }
        public bool CanCollect { get; set; } = true;
    }

    private sealed class SimulatedCheckout(GatewayCheckoutRequest request, string seller)
    {
        public GatewayCheckoutRequest Request { get; } = request;
        public string Seller { get; } = seller;
        public GatewayPaymentState State { get; set; } = GatewayPaymentState.Open;
        public string? PaymentId { get; set; }
        public decimal? PaidAmount { get; set; }
        public DateTimeOffset? ConfirmedAt { get; set; }
        public string? Detail { get; set; }
        public GatewaySettlement? Settlement { get; set; }
    }
}

public sealed record SimulatedCheckoutView(string ProviderReference, GatewayCheckoutRequest Request, GatewayPaymentState State);
