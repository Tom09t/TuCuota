using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using TuCuota.Modules.Payments.Domain;

namespace TuCuota.Modules.Payments.Gateway;

/// <summary>Configuración del adaptador. Ningún valor secreto se guarda en el repositorio (AGENTS.md).</summary>
public sealed class MercadoPagoOptions
{
    public Uri ApiBaseUrl { get; set; } = new("https://api.mercadopago.com/");
    public Uri AuthorizationBaseUrl { get; set; } = new("https://auth.mercadopago.com/authorization");
    /// <summary>Identificador de la aplicación de TuCuota en Mercado Pago (no es secreto).</summary>
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    /// <summary>
    /// Token de la aplicación para consultar órdenes notificadas por webhook. Puede faltar cuando el entorno lo agrega en la salida
    /// (secreto de red del contenedor de desarrollo).
    /// </summary>
    public string? AccessToken { get; set; }
    /// <summary>Origen público absoluto para las URL de retorno de Checkout Pro (por ejemplo, <c>https://tucuota.example</c>).</summary>
    public string? PublicBaseUrl { get; set; }
    /// <summary>
    /// DEC-170: mientras sea falso, el adaptador sólo opera si Mercado Pago identifica la cuenta como de prueba (<c>test_user</c>), tanto
    /// la de la aplicación como la de cada cuenta receptora. Habilitar dinero real exige el gate de Producción.
    /// </summary>
    public bool AllowLiveAccounts { get; set; }
}

/// <summary>
/// R6.4 — Adaptador de Checkout Pro con la API de Orders (decisión de Tomi, 2026-12-03). Crea la orden con el token de la cuenta
/// receptora de la disciplina, con <c>marketplace_fee</c> = cargo de servicio (E2) y vencimiento (E3); consulta el estado real y
/// resuelve el OAuth de vinculación (E4–E6). Verificado contra el sandbox: ver <c>docs/r6/R6_MERCADOPAGO.md</c>.
/// </summary>
public sealed class MercadoPagoGateway(HttpClient http, MercadoPagoOptions options, TimeProvider clock) : IPaymentGateway
{
    private static readonly HashSet<string> Topics = new(StringComparer.Ordinal) { "order" };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };
    private bool? _applicationIsTest;

    public string Provider => GatewayProviders.MercadoPago;
    public IReadOnlySet<string> NotificationTopics => Topics;

    public async Task<GatewayCheckoutSession> CreateCheckoutAsync(GatewayCheckoutRequest request, CancellationToken cancellationToken)
    {
        var minutes = Math.Max(1, (int)Math.Ceiling((request.ExpiresAt - clock.GetUtcNow()).TotalMinutes));
        if (request.Channel == CheckoutChannels.Qr) return await CreateQrOrderAsync(request, minutes, cancellationToken);
        var returnUrl = AbsoluteReturnUrl(request);
        var body = new OrderRequest("online", "manual", Amount(request.Total), request.ExternalReference, $"PT{minutes}M", "TuCuota",
            request.MarketplaceFee > 0 ? Amount(request.MarketplaceFee) : null,
            request.Items.Select(x => new OrderItem(x.Title, Amount(x.Amount), 1)).ToList(),
            new OrderConfig(new OnlineConfig(returnUrl, returnUrl, returnUrl, "approved")));
        using var message = new HttpRequestMessage(HttpMethod.Post, "v1/orders") { Content = JsonContent.Create(body, options: Json) };
        Authorize(message, request.SellerAccessToken);
        // La clave idempotente de TuCuota evita dos órdenes si se repite la creación (verificado en sandbox).
        message.Headers.Add("X-Idempotency-Key", request.IdempotencyKey);
        var order = await SendAsync<OrderResponse>(message, cancellationToken);
        if (order.Id is null || order.CheckoutUrl is null) throw new GatewayUnavailableException("mercadopago_order_without_checkout_url");
        return new GatewayCheckoutSession(order.Id, order.CheckoutUrl, request.ExpiresAt);
    }

    /// <summary>
    /// QR dinámico con la API de Orders (<c>type: qr</c>, <c>config.qr.mode: dynamic</c>): un código de un solo uso por checkout, con el mismo
    /// importe, vencimiento y <c>marketplace_fee</c> que el pago online. El contenido a mostrar viene en <c>type_response.qr_data</c>.
    /// Pendiente de verificar contra el sandbox (docs/r6/R6_QR.md).
    /// </summary>
    private async Task<GatewayCheckoutSession> CreateQrOrderAsync(GatewayCheckoutRequest request, int minutes, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.QrPosExternalId)) throw new GatewayUnavailableException("mercadopago_qr_pos_missing");
        var body = new QrOrderRequest("qr", Amount(request.Total), request.ExternalReference, $"PT{minutes}M", "TuCuota",
            request.MarketplaceFee > 0 ? Amount(request.MarketplaceFee) : null,
            request.Items.Select(x => new QrOrderItem(x.Title, Amount(x.Amount), 1, "unit")).ToList(),
            new QrOrderConfig(new QrConfig(request.QrPosExternalId, "dynamic")),
            new QrTransactions([new QrPayment(Amount(request.Total))]));
        using var message = new HttpRequestMessage(HttpMethod.Post, "v1/orders") { Content = JsonContent.Create(body, options: Json) };
        Authorize(message, request.SellerAccessToken);
        message.Headers.Add("X-Idempotency-Key", request.IdempotencyKey);
        var order = await SendAsync<QrOrderResponse>(message, cancellationToken);
        if (order.Id is null || string.IsNullOrWhiteSpace(order.TypeResponse?.QrData)) throw new GatewayUnavailableException("mercadopago_order_without_qr_data");
        // Sin página de pago: el responsable escanea el QR desde su billetera. La URL queda vacía a propósito.
        return new GatewayCheckoutSession(order.Id, string.Empty, request.ExpiresAt, order.TypeResponse.QrData);
    }

    /// <summary>
    /// Alta idempotente de sucursal (<c>/users/{user_id}/stores</c>) y caja (<c>/v2/pos</c>) con identificadores externos propios: si ya
    /// existen, se reutilizan. Mercado Pago pide el domicilio real de la sucursal.
    /// </summary>
    public async Task<GatewayQrPointOfSale> CreateQrPointOfSaleAsync(GatewayQrPointOfSaleRequest request, CancellationToken cancellationToken)
    {
        var seller = Uri.EscapeDataString(request.SellerAccountId);
        string? storeId;
        using (var search = new HttpRequestMessage(HttpMethod.Get, $"users/{seller}/stores/search?external_id={Uri.EscapeDataString(request.ExternalStoreId)}"))
        {
            Authorize(search, request.SellerAccessToken);
            var found = (await SendAsync<SearchResponse<StoreResponse>>(search, cancellationToken)).Results;
            storeId = found is { Count: > 0 } ? found[0].Id?.ToString(CultureInfo.InvariantCulture) : null;
        }
        if (storeId is null)
        {
            var store = new StoreRequest(request.Name, request.ExternalStoreId, new StoreLocation(request.StreetNumber, request.StreetName, request.CityName,
                request.StateName, request.Latitude, request.Longitude, "TuCuota"));
            using var create = new HttpRequestMessage(HttpMethod.Post, $"users/{seller}/stores") { Content = JsonContent.Create(store, options: Json) };
            Authorize(create, request.SellerAccessToken);
            storeId = (await SendAsync<StoreResponse>(create, cancellationToken)).Id?.ToString(CultureInfo.InvariantCulture)
                ?? throw new GatewayUnavailableException("mercadopago_store_without_id");
        }
        using (var search = new HttpRequestMessage(HttpMethod.Get, $"pos?external_id={Uri.EscapeDataString(request.ExternalPosId)}"))
        {
            Authorize(search, request.SellerAccessToken);
            if ((await SendAsync<SearchResponse<PosResponse>>(search, cancellationToken)).Results is { Count: > 0 }) return new GatewayQrPointOfSale(storeId, request.ExternalPosId);
        }
        var pos = new PosRequest(request.Name, storeId, request.ExternalPosId, new PosConfig(new PosQrConfig("pdv")));
        using (var create = new HttpRequestMessage(HttpMethod.Post, "v2/pos") { Content = JsonContent.Create(pos, options: Json) })
        {
            Authorize(create, request.SellerAccessToken);
            create.Headers.Add("X-Idempotency-Key", request.IdempotencyKey);
            await SendAsync<PosResponse>(create, cancellationToken);
        }
        return new GatewayQrPointOfSale(storeId, request.ExternalPosId);
    }

    public async Task<GatewayCheckoutStatus> GetCheckoutStatusAsync(string providerReference, string sellerAccessToken, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, $"v1/orders/{Uri.EscapeDataString(providerReference)}");
        Authorize(message, sellerAccessToken);
        return Map(await SendAsync<OrderResponse>(message, cancellationToken));
    }

    /// <summary>Traduce la orden a los estados del puerto. Ante cualquier duda, el resultado nunca permite imputar.</summary>
    internal static GatewayCheckoutStatus Map(OrderResponse order)
    {
        var payments = order.Transactions?.Payments ?? [];
        var paid = payments.FirstOrDefault(x => x.Status == "processed");
        var first = payments.Count > 0 ? payments[0] : null;
        var last = payments.Count > 0 ? payments[^1] : null;
        var detail = order.StatusDetail ?? order.Status;
        var confirmedAt = order.LastUpdatedDate;
        return order.Status switch
        {
            "processed" when order.StatusDetail is "accredited" && paid is not null =>
                new(GatewayPaymentState.Approved, paid.Id, ParseAmount(order.TotalPaidAmount), order.Currency, confirmedAt, detail),
            // Devuelta o contracargada antes de imputar: se informa como aprobación sin importe, que el checkout deja incierto (SPEC-019).
            "processed" or "refunded" or "charged_back" =>
                new(GatewayPaymentState.Approved, paid?.Id ?? first?.Id, null, order.Currency, confirmedAt, detail),
            "created" => new(GatewayPaymentState.Open, null, null, order.Currency, null, detail),
            "processing" or "action_required" => new(GatewayPaymentState.InProcess, first?.Id, null, order.Currency, null, detail),
            "failed" => new(GatewayPaymentState.Rejected, last?.Id, null, order.Currency, null, last?.StatusDetail ?? detail),
            // Sandbox 2026-12-03: una orden vencida sin pago pasa a canceled/expired unos minutos después de su vencimiento.
            "canceled" or "cancelled" when order.StatusDetail == "expired" => new(GatewayPaymentState.Expired, null, null, order.Currency, null, detail),
            "canceled" or "cancelled" => new(GatewayPaymentState.Cancelled, null, null, order.Currency, null, detail),
            "expired" => new(GatewayPaymentState.Expired, null, null, order.Currency, null, detail),
            // Un estado nuevo o desconocido nunca se interpreta: se reintenta y, si persiste, R6.6 lo trata como incierto.
            _ => throw new GatewayUnavailableException($"mercadopago_unknown_order_status:{order.Status}"),
        };
    }

    public async Task<string?> FindExternalReferenceAsync(string topic, string resourceId, CancellationToken cancellationToken)
    {
        if (topic != "order") return null;
        using var message = new HttpRequestMessage(HttpMethod.Get, $"v1/orders/{Uri.EscapeDataString(resourceId)}");
        Authorize(message, options.AccessToken);
        try { return (await SendAsync<OrderResponse>(message, cancellationToken)).ExternalReference; }
        catch (GatewayNotFoundException) { return null; }
    }

    /// <summary>
    /// R6.7 — La orden no informa la liquidación: se busca el pago por <c>external_reference</c> en <c>/v1/payments/search</c> con el token de la
    /// cuenta receptora (sandbox 2026-12-03: <c>money_release_status</c>, <c>money_release_date</c>, <c>fee_details</c> y
    /// <c>transaction_details.net_received_amount</c>).
    /// </summary>
    public async Task<GatewaySettlement> GetSettlementAsync(string externalReference, string sellerAccessToken, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get,
            $"v1/payments/search?external_reference={Uri.EscapeDataString(externalReference)}&sort=date_created&criteria=desc&limit=20");
        Authorize(message, sellerAccessToken);
        PaymentSearchResponse search;
        try { search = await SendAsync<PaymentSearchResponse>(message, cancellationToken); }
        catch (GatewayNotFoundException) { return new(GatewaySettlementState.NotFound, null, null, null, null, null, null, "not_found"); }
        return MapSettlement(search.Results ?? []);
    }

    /// <summary>Traduce los pagos de la referencia. Un pago aprobado prevalece; una devolución o contracargo se informa como reversión.</summary>
    internal static GatewaySettlement MapSettlement(IReadOnlyList<PaymentResult> results)
    {
        var payment = results.FirstOrDefault(x => x.Status is "approved" or "in_mediation")
            ?? results.FirstOrDefault(x => x.Status is "refunded" or "charged_back");
        if (payment is null) return new(GatewaySettlementState.NotFound, null, null, null, null, null, null, "not_found");
        var fees = payment.FeeDetails ?? [];
        var gatewayFee = fees.Where(x => x.Type is not "application_fee" && x.FeePayer is null or "collector").Sum(x => x.Amount ?? 0m);
        var platformFee = fees.Where(x => x.Type == "application_fee").Sum(x => x.Amount ?? 0m);
        var id = payment.Id?.ToString(CultureInfo.InvariantCulture);
        if (payment.Status is "refunded" or "charged_back")
            return new(GatewaySettlementState.Reversed, id, payment.TransactionAmount, gatewayFee, platformFee, null, payment.MoneyReleaseDate, payment.Status);
        var state = payment.MoneyReleaseStatus == "released" ? GatewaySettlementState.Released : GatewaySettlementState.Pending;
        var detail = payment.Status == "in_mediation" ? "in_mediation" : payment.MoneyReleaseStatus ?? "pending";
        return new(state, id, payment.TransactionAmount, gatewayFee, platformFee, payment.TransactionDetails?.NetReceivedAmount, payment.MoneyReleaseDate, detail);
    }

    public string BuildAuthorizationUrl(string state, string redirectUri)
    {
        if (string.IsNullOrWhiteSpace(options.ClientId)) throw new GatewayUnavailableException("mercadopago_client_id_missing");
        return $"{options.AuthorizationBaseUrl}?client_id={Uri.EscapeDataString(options.ClientId)}&response_type=code&platform_id=mp" +
            $"&state={Uri.EscapeDataString(state)}&redirect_uri={Uri.EscapeDataString(redirectUri)}";
    }

    public Task<GatewaySellerCredentials> ExchangeAuthorizationCodeAsync(string code, string redirectUri, CancellationToken cancellationToken) =>
        TokenAsync(new Dictionary<string, string> { ["grant_type"] = "authorization_code", ["code"] = code, ["redirect_uri"] = redirectUri }, cancellationToken);

    public Task<GatewaySellerCredentials> RefreshCredentialsAsync(string refreshToken, CancellationToken cancellationToken) =>
        TokenAsync(new Dictionary<string, string> { ["grant_type"] = "refresh_token", ["refresh_token"] = refreshToken }, cancellationToken);

    public async Task<GatewaySellerAccount> GetSellerAccountAsync(string accessToken, CancellationToken cancellationToken)
    {
        var user = await UserAsync(accessToken, cancellationToken);
        // DEC-170: sin el gate de Producción sólo se vinculan cuentas de prueba.
        if (!options.AllowLiveAccounts && !user.IsTest) throw new GatewayAuthorizationException("live_account_not_allowed");
        return new GatewaySellerAccount(user.Id!.Value.ToString(CultureInfo.InvariantCulture), user.Email ?? user.Nickname ?? $"Cuenta {user.Id}");
    }

    /// <summary>R6.5 — Verifica con <c>/users/me</c> que la cuenta siga habilitada para vender, sin crear cobros (SPEC-018).</summary>
    public async Task<GatewaySellerCheck> CheckSellerAsync(string accessToken, CancellationToken cancellationToken)
    {
        var user = await UserAsync(accessToken, cancellationToken);
        if (!options.AllowLiveAccounts && !user.IsTest) return new GatewaySellerCheck(false, "live_account_not_allowed");
        if (user.Status?.SiteStatus is { } site && site != "active") return new GatewaySellerCheck(false, $"site_status_{site}");
        if (user.Status?.Sell?.Allow == false) return new GatewaySellerCheck(false, "sell_not_allowed");
        return new GatewaySellerCheck(true, null);
    }

    private async Task<GatewaySellerCredentials> TokenAsync(Dictionary<string, string> grant, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.ClientId) || string.IsNullOrWhiteSpace(options.ClientSecret))
            throw new GatewayUnavailableException("mercadopago_oauth_not_configured");
        grant["client_id"] = options.ClientId; grant["client_secret"] = options.ClientSecret;
        using var message = new HttpRequestMessage(HttpMethod.Post, "oauth/token") { Content = new FormUrlEncodedContent(grant) };
        TokenResponse token;
        try { token = await SendAsync<TokenResponse>(message, cancellationToken); }
        catch (GatewayNotFoundException) { throw new GatewayAuthorizationException("invalid_grant"); }
        if (token.AccessToken is null || token.UserId is null) throw new GatewayAuthorizationException("invalid_token_response");
        return new GatewaySellerCredentials(token.AccessToken, token.RefreshToken, clock.GetUtcNow().AddSeconds(token.ExpiresIn ?? 0),
            token.UserId.Value.ToString(CultureInfo.InvariantCulture));
    }

    private async Task<UserResponse> UserAsync(string? accessToken, CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(HttpMethod.Get, "users/me");
        Authorize(message, accessToken);
        var user = await SendAsync<UserResponse>(message, cancellationToken);
        if (user.Id is null) throw new GatewayAuthorizationException("invalid_user_response");
        return user;
    }

    /// <summary>DEC-170: verifica una vez que la aplicación opera con una cuenta de prueba antes de crear cobros.</summary>
    private async Task EnsureAllowedAsync(CancellationToken cancellationToken)
    {
        if (options.AllowLiveAccounts || _applicationIsTest == true) return;
        _applicationIsTest ??= (await UserAsync(options.AccessToken, cancellationToken)).IsTest;
        if (_applicationIsTest != true) throw new GatewayUnavailableException("mercadopago_live_mode_not_allowed");
    }

    private async Task<T> SendAsync<T>(HttpRequestMessage message, CancellationToken cancellationToken)
    {
        var path = message.RequestUri?.OriginalString;
        if (path != "users/me") await EnsureAllowedAsync(cancellationToken);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        HttpResponseMessage response;
        try { response = await http.SendAsync(message, cancellationToken); }
        catch (HttpRequestException exception) { throw new GatewayUnavailableException("mercadopago_unreachable", exception); }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested) { throw new GatewayUnavailableException("mercadopago_timeout", exception); }
        using (response)
        {
            switch (response.StatusCode)
            {
                case HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden:
                    throw new GatewayAuthorizationException($"mercadopago_{(int)response.StatusCode}");
                case HttpStatusCode.NotFound:
                    throw new GatewayNotFoundException();
                case HttpStatusCode.BadRequest when path == "oauth/token":
                    throw new GatewayAuthorizationException("invalid_grant");
            }
            // 4xx de validación, 429 y 5xx: nunca concluyentes. Se registra el código, nunca el cuerpo (puede traer datos personales).
            if (!response.IsSuccessStatusCode) throw new GatewayUnavailableException($"mercadopago_http_{(int)response.StatusCode}");
            return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken) ?? throw new GatewayUnavailableException("mercadopago_empty_response");
        }
    }

    /// <summary>Con token explícito se usa ése; sin token, el entorno agrega la credencial de la aplicación en la salida.</summary>
    private static void Authorize(HttpRequestMessage message, string? accessToken)
    {
        if (!string.IsNullOrWhiteSpace(accessToken)) message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
    }

    private string AbsoluteReturnUrl(GatewayCheckoutRequest request)
    {
        var origin = options.PublicBaseUrl?.TrimEnd('/') ?? throw new GatewayUnavailableException("mercadopago_public_base_url_missing");
        return $"{origin}{request.ReturnUrl}?checkout={request.CheckoutId}";
    }

    private static string Amount(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static decimal? ParseAmount(string? value) =>
        decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? amount : null;

    private sealed class GatewayNotFoundException() : Exception("not found");

    private sealed record OrderRequest(string Type, [property: JsonPropertyName("processing_mode")] string ProcessingMode,
        [property: JsonPropertyName("total_amount")] string TotalAmount, [property: JsonPropertyName("external_reference")] string ExternalReference,
        [property: JsonPropertyName("expiration_time")] string ExpirationTime, string Description,
        [property: JsonPropertyName("marketplace_fee")] string? MarketplaceFee, IReadOnlyList<OrderItem> Items, OrderConfig Config);

    private sealed record QrOrderRequest(string Type, [property: JsonPropertyName("total_amount")] string TotalAmount,
        [property: JsonPropertyName("external_reference")] string ExternalReference, [property: JsonPropertyName("expiration_time")] string ExpirationTime,
        string Description, [property: JsonPropertyName("marketplace_fee")] string? MarketplaceFee, IReadOnlyList<QrOrderItem> Items, QrOrderConfig Config,
        QrTransactions Transactions);
    private sealed record QrOrderItem(string Title, [property: JsonPropertyName("unit_price")] string UnitPrice, int Quantity,
        [property: JsonPropertyName("unit_measure")] string UnitMeasure);
    private sealed record QrOrderConfig(QrConfig Qr);
    private sealed record QrConfig([property: JsonPropertyName("external_pos_id")] string ExternalPosId, string Mode);
    private sealed record QrTransactions(IReadOnlyList<QrPayment> Payments);
    private sealed record QrPayment(string Amount);
    private sealed record QrOrderResponse(string? Id, [property: JsonPropertyName("type_response")] QrTypeResponse? TypeResponse);
    private sealed record QrTypeResponse([property: JsonPropertyName("qr_data")] string? QrData);
    private sealed record SearchResponse<T>(IReadOnlyList<T>? Results);
    private sealed record StoreRequest(string Name, [property: JsonPropertyName("external_id")] string ExternalId, StoreLocation Location);
    private sealed record StoreLocation([property: JsonPropertyName("street_number")] string StreetNumber, [property: JsonPropertyName("street_name")] string StreetName,
        [property: JsonPropertyName("city_name")] string CityName, [property: JsonPropertyName("state_name")] string StateName, decimal? Latitude, decimal? Longitude,
        string Reference);
    private sealed record StoreResponse(long? Id);
    private sealed record PosRequest(string Name, [property: JsonPropertyName("store_id")] string StoreId, [property: JsonPropertyName("external_id")] string ExternalId,
        PosConfig Config);
    private sealed record PosConfig(PosQrConfig Qr);
    private sealed record PosQrConfig([property: JsonPropertyName("operating_mode")] string OperatingMode);
    private sealed record PosResponse(long? Id);
    private sealed record OrderItem(string Title, [property: JsonPropertyName("unit_price")] string UnitPrice, int Quantity);
    private sealed record OrderConfig(OnlineConfig Online);
    private sealed record OnlineConfig([property: JsonPropertyName("success_url")] string SuccessUrl, [property: JsonPropertyName("failure_url")] string FailureUrl,
        [property: JsonPropertyName("pending_url")] string PendingUrl, [property: JsonPropertyName("auto_return")] string AutoReturn);

    internal sealed record OrderResponse(string? Id, string? Status, [property: JsonPropertyName("status_detail")] string? StatusDetail,
        [property: JsonPropertyName("external_reference")] string? ExternalReference, [property: JsonPropertyName("checkout_url")] string? CheckoutUrl,
        [property: JsonPropertyName("total_paid_amount")] string? TotalPaidAmount, string? Currency,
        [property: JsonPropertyName("last_updated_date")] DateTimeOffset? LastUpdatedDate, OrderTransactions? Transactions);

    internal sealed record OrderTransactions(IReadOnlyList<OrderPayment>? Payments);
    internal sealed record OrderPayment(string? Id, string? Status, [property: JsonPropertyName("status_detail")] string? StatusDetail,
        [property: JsonPropertyName("paid_amount")] string? PaidAmount);

    internal sealed record PaymentSearchResponse(IReadOnlyList<PaymentResult>? Results);
    internal sealed record PaymentResult(long? Id, string? Status, [property: JsonPropertyName("transaction_amount")] decimal? TransactionAmount,
        [property: JsonPropertyName("money_release_status")] string? MoneyReleaseStatus,
        [property: JsonPropertyName("money_release_date")] DateTimeOffset? MoneyReleaseDate,
        [property: JsonPropertyName("fee_details")] IReadOnlyList<PaymentFee>? FeeDetails,
        [property: JsonPropertyName("transaction_details")] PaymentTransactionDetails? TransactionDetails);
    internal sealed record PaymentFee(string? Type, decimal? Amount, [property: JsonPropertyName("fee_payer")] string? FeePayer);
    internal sealed record PaymentTransactionDetails([property: JsonPropertyName("net_received_amount")] decimal? NetReceivedAmount);

    private sealed record TokenResponse([property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken, [property: JsonPropertyName("expires_in")] long? ExpiresIn,
        [property: JsonPropertyName("user_id")] long? UserId);

    private sealed record UserStatus([property: JsonPropertyName("site_status")] string? SiteStatus, UserPermission? Sell);
    private sealed record UserPermission(bool? Allow);

    private sealed record UserResponse(long? Id, string? Email, string? Nickname, IReadOnlyList<string>? Tags, UserStatus? Status)
    {
        public bool IsTest => Tags?.Contains("test_user") == true;
    }
}
