using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Payments.Gateway;

namespace TuCuota.IntegrationTests;

/// <summary>
/// R6.4 — Adaptador de Mercado Pago (Checkout Pro, API de Orders). Las respuestas simuladas reproducen las que devolvió el sandbox el
/// 2026-12-03; la prueba contra el sandbox real corre sólo con <c>TUCUOTA_MP_SANDBOX=1</c> y la credencial de prueba en la salida.
/// </summary>
public sealed partial class MercadoPagoGatewayTests
{
    private const string TestUser = """{"id":3898018965,"nickname":"TESTUSER1","email":"test_user_1@testuser.com","tags":["test_user","normal"]}""";
    private const string LiveUser = """{"id":1234,"nickname":"REAL","email":"real@example.test","tags":["normal"]}""";
    private static readonly DateTimeOffset Now = new(2027, 1, 3, 15, 0, 0, TimeSpan.Zero);

    [Fact]
    [Trait("SPEC", "SPEC-017;SPEC-019")]
    public async Task CreatesCheckoutProOrderWithSellerTokenServiceChargeExpiryAndIdempotencyKey()
    {
        var handler = new FakeHandler();
        handler.On("GET users/me", 200, TestUser);
        handler.On("POST v1/orders", 201, """{"id":"ORDTST01","status":"created","checkout_url":"https://www.mercadopago.com.ar/checkout/v1/redirect?order_id=ORDTST01"}""");
        var gateway = Gateway(handler);
        var checkoutId = Guid.NewGuid();
        var reference = CheckoutReference.Format(Guid.NewGuid(), checkoutId);
        var session = await gateway.CreateCheckoutAsync(new GatewayCheckoutRequest(checkoutId, Guid.NewGuid(), Guid.NewGuid(), reference, "ARS",
            [new GatewayCheckoutItem(Guid.NewGuid(), "Cuota 2027-01", 10500m)], 10500m, 500m, Now.AddMinutes(60), "checkout-key", "/portal", "seller-token"), TestContext.Current.CancellationToken);

        Assert.Equal("ORDTST01", session.ProviderReference);
        Assert.StartsWith("https://www.mercadopago.com.ar/checkout/", session.RedirectUrl, StringComparison.Ordinal);
        var request = handler.Requests.Single(x => x.Key == "POST v1/orders");
        Assert.Equal("Bearer seller-token", request.Authorization);
        Assert.Equal("checkout-key", request.IdempotencyKey);
        using var body = JsonDocument.Parse(request.Body!);
        var root = body.RootElement;
        Assert.Equal("online", root.GetProperty("type").GetString()); Assert.Equal("manual", root.GetProperty("processing_mode").GetString());
        Assert.Equal("10500.00", root.GetProperty("total_amount").GetString()); Assert.Equal("500.00", root.GetProperty("marketplace_fee").GetString());
        Assert.Equal("PT60M", root.GetProperty("expiration_time").GetString());
        Assert.Equal(reference, root.GetProperty("external_reference").GetString());
        Assert.Equal($"https://tucuota.example/portal?checkout={checkoutId}", root.GetProperty("config").GetProperty("online").GetProperty("success_url").GetString());
        Assert.False(root.TryGetProperty("notification_url", out _));
        // La API de Orders rechaza puntos y más de 64 caracteres en external_reference (sandbox, 2026-12-03).
        Assert.Matches(ExternalReferencePattern(), reference);
        Assert.True(CheckoutReference.TryParse(reference, out _, out var parsed)); Assert.Equal(checkoutId, parsed);
        Assert.False(CheckoutReference.TryParse(reference[..^1] + "!", out _, out _));
    }

    [Theory]
    [InlineData("""{"id":"O1","status":"processed","status_detail":"accredited","total_paid_amount":"1050.00","currency":"ARS","last_updated_date":"2026-12-03T18:31:02.041Z","transactions":{"payments":[{"id":"PAY01","status":"processed","status_detail":"accredited","paid_amount":"1050.00"}]}}""", GatewayPaymentState.Approved, "PAY01", "1050.00")]
    [InlineData("""{"id":"O1","status":"failed","status_detail":"failed","total_paid_amount":"0.00","currency":"ARS","transactions":{"payments":[{"id":"PAY02","status":"failed","status_detail":"rejected_by_issuer"}]}}""", GatewayPaymentState.Rejected, "PAY02", null)]
    [InlineData("""{"id":"O1","status":"canceled","status_detail":"canceled","currency":"ARS"}""", GatewayPaymentState.Cancelled, null, null)]
    [InlineData("""{"id":"O1","status":"created","currency":"ARS"}""", GatewayPaymentState.Open, null, null)]
    [InlineData("""{"id":"O1","status":"expired","status_detail":"expired","currency":"ARS"}""", GatewayPaymentState.Expired, null, null)]
    [InlineData("""{"id":"O1","status":"canceled","status_detail":"expired","currency":"ARS"}""", GatewayPaymentState.Expired, null, null)]
    [InlineData("""{"id":"O1","status":"action_required","status_detail":"waiting_capture","currency":"ARS","transactions":{"payments":[{"id":"PAY03","status":"action_required"}]}}""", GatewayPaymentState.InProcess, "PAY03", null)]
    // Devuelta antes de imputar: aprobación sin importe, que el checkout deja incierto.
    [InlineData("""{"id":"O1","status":"refunded","status_detail":"refunded","total_paid_amount":"1050.00","currency":"ARS","transactions":{"payments":[{"id":"PAY04","status":"refunded"}]}}""", GatewayPaymentState.Approved, "PAY04", null)]
    public async Task MapsOrderStatusWithoutEverSettlingDoubtfulResults(string order, GatewayPaymentState state, string? paymentId, string? paid)
    {
        var handler = new FakeHandler();
        handler.On("GET users/me", 200, TestUser);
        handler.On("GET v1/orders/O1", 200, order);
        var status = await Gateway(handler).GetCheckoutStatusAsync("O1", "seller-token", TestContext.Current.CancellationToken);
        Assert.Equal(state, status.State); Assert.Equal(paymentId, status.ProviderPaymentId);
        Assert.Equal(paid is null ? null : decimal.Parse(paid, System.Globalization.CultureInfo.InvariantCulture), status.PaidAmount);
        Assert.Equal("Bearer seller-token", handler.Requests.Single(x => x.Key == "GET v1/orders/O1").Authorization);
    }

    [Theory]
    [Trait("SPEC", "SPEC-009")]
    // Forma real del sandbox (2026-12-03): pago aprobado, liberación pendiente, costo de Mercado Pago a cargo del vendedor.
    [InlineData("""{"results":[{"id":192015829049,"status":"approved","transaction_amount":1050,"money_release_status":"pending","money_release_date":"2026-12-21T14:31:01.000-04:00","fee_details":[{"type":"mercadopago_fee","amount":43.05,"fee_payer":"collector"},{"type":"application_fee","amount":50,"fee_payer":"collector"}],"transaction_details":{"net_received_amount":956.95}}]}""",
        GatewaySettlementState.Pending, "192015829049", "1050", "43.05", "50", "956.95")]
    [InlineData("""{"results":[{"id":2,"status":"rejected","transaction_amount":1050,"money_release_status":"pending"},{"id":1,"status":"approved","transaction_amount":1050,"money_release_status":"released","fee_details":[{"type":"mercadopago_fee","amount":43.05,"fee_payer":"collector"}],"transaction_details":{"net_received_amount":1006.95}}]}""",
        GatewaySettlementState.Released, "1", "1050", "43.05", "0", "1006.95")]
    [InlineData("""{"results":[{"id":3,"status":"refunded","transaction_amount":1050,"money_release_status":"released"}]}""",
        GatewaySettlementState.Reversed, "3", "1050", "0", "0", null)]
    [InlineData("""{"results":[{"id":4,"status":"rejected","transaction_amount":1050}]}""", GatewaySettlementState.NotFound, null, null, null, null, null)]
    [InlineData("""{"results":[]}""", GatewaySettlementState.NotFound, null, null, null, null, null)]
    public async Task ReadsSettlementFromPaymentsSearchWithSellerToken(string search, GatewaySettlementState state, string? id, string? gross,
        string? gatewayFee, string? platformFee, string? net)
    {
        var handler = new FakeHandler();
        handler.On("GET users/me", 200, TestUser);
        handler.On("GET v1/payments/search", 200, search);
        var settlement = await Gateway(handler).GetSettlementAsync("tc2-ref", "seller-token", TestContext.Current.CancellationToken);
        static decimal? D(string? v) => v is null ? null : decimal.Parse(v, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(state, settlement.State); Assert.Equal(id, settlement.ProviderPaymentId); Assert.Equal(D(gross), settlement.GrossAmount);
        Assert.Equal(D(gatewayFee), settlement.GatewayFee); Assert.Equal(D(platformFee), settlement.PlatformFee); Assert.Equal(D(net), settlement.NetAmount);
        Assert.Equal("Bearer seller-token", handler.Requests.Single(x => x.Key == "GET v1/payments/search").Authorization);
    }

    [Fact]
    public async Task ProviderFailuresAreNeverConclusive()
    {
        var handler = new FakeHandler();
        handler.On("GET users/me", 200, TestUser);
        handler.On("GET v1/orders/UNKNOWN", 200, """{"id":"UNKNOWN","status":"brand_new_status"}""");
        handler.On("GET v1/orders/LIMIT", 429, """{"errors":[{"code":"too_many_requests"}]}""");
        handler.On("GET v1/orders/DOWN", 500, "{}");
        handler.On("GET v1/orders/DENIED", 401, """{"errors":[{"code":"invalid_credentials"}]}""");
        handler.On("GET v1/orders/MISSING", 404, """{"errors":[{"code":"order_not_found"}]}""");
        var gateway = Gateway(handler);
        await Assert.ThrowsAsync<GatewayUnavailableException>(() => gateway.GetCheckoutStatusAsync("UNKNOWN", "t", TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<GatewayUnavailableException>(() => gateway.GetCheckoutStatusAsync("LIMIT", "t", TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<GatewayUnavailableException>(() => gateway.GetCheckoutStatusAsync("DOWN", "t", TestContext.Current.CancellationToken));
        await Assert.ThrowsAsync<GatewayAuthorizationException>(() => gateway.GetCheckoutStatusAsync("DENIED", "t", TestContext.Current.CancellationToken));
        Assert.Null(await gateway.FindExternalReferenceAsync("order", "MISSING", TestContext.Current.CancellationToken));
        Assert.Null(await gateway.FindExternalReferenceAsync("payment", "PAY01", TestContext.Current.CancellationToken));
        Assert.Equal(["order"], gateway.NotificationTopics);
    }

    [Fact]
    [Trait("DEC", "DEC-170")]
    public async Task RefusesLiveAccountsUntilTheProductionGate()
    {
        var handler = new FakeHandler();
        handler.On("GET users/me", 200, LiveUser);
        var gateway = Gateway(handler);
        var exception = await Assert.ThrowsAsync<GatewayUnavailableException>(() => gateway.GetCheckoutStatusAsync("O1", "t", TestContext.Current.CancellationToken));
        Assert.Equal("mercadopago_live_mode_not_allowed", exception.Message);
        Assert.DoesNotContain(handler.Requests, x => x.Key.StartsWith("GET v1/orders", StringComparison.Ordinal));
        var seller = await Assert.ThrowsAsync<GatewayAuthorizationException>(() => gateway.GetSellerAccountAsync("seller-token", TestContext.Current.CancellationToken));
        Assert.Equal("live_account_not_allowed", seller.Message);
    }

    [Fact]
    [Trait("SPEC", "SPEC-017")]
    public async Task LinksSellerWithOAuthCodeVerifiesTestAccountAndRenews()
    {
        var handler = new FakeHandler();
        handler.On("GET users/me", 200, TestUser);
        handler.On("POST oauth/token", 200, """{"access_token":"APP_USR-seller","refresh_token":"TG-refresh","expires_in":15552000,"user_id":3898018965,"public_key":"APP_USR-pk"}""");
        var gateway = Gateway(handler);
        var url = new Uri(gateway.BuildAuthorizationUrl("state-123", "https://tucuota.example/api/payments/connection/callback"));
        Assert.Equal("auth.mercadopago.com", url.Host);
        var query = System.Web.HttpUtility.ParseQueryString(url.Query);
        Assert.Equal("app-123", query["client_id"]); Assert.Equal("code", query["response_type"]); Assert.Equal("state-123", query["state"]);
        Assert.Equal("https://tucuota.example/api/payments/connection/callback", query["redirect_uri"]);

        var credentials = await gateway.ExchangeAuthorizationCodeAsync("TG-code", "https://tucuota.example/api/payments/connection/callback", TestContext.Current.CancellationToken);
        Assert.Equal("3898018965", credentials.SellerAccountId); Assert.Equal(Now.AddDays(180), credentials.ExpiresAt);
        Assert.DoesNotContain("APP_USR-seller", credentials.ToString(), StringComparison.Ordinal);
        var form = System.Web.HttpUtility.ParseQueryString(handler.Requests.Last(x => x.Key == "POST oauth/token").Body!);
        Assert.Equal("authorization_code", form["grant_type"]); Assert.Equal("TG-code", form["code"]); Assert.Equal("secret-xyz", form["client_secret"]);
        var account = await gateway.GetSellerAccountAsync(credentials.AccessToken, TestContext.Current.CancellationToken);
        Assert.Equal("3898018965", account.SellerAccountId); Assert.Equal("test_user_1@testuser.com", account.Label);
        await gateway.RefreshCredentialsAsync("TG-refresh", TestContext.Current.CancellationToken);
        Assert.Equal("refresh_token", System.Web.HttpUtility.ParseQueryString(handler.Requests.Last(x => x.Key == "POST oauth/token").Body!)["grant_type"]);

        handler.On("POST oauth/token", 400, """{"error":"invalid_grant"}""");
        await Assert.ThrowsAsync<GatewayAuthorizationException>(() => gateway.RefreshCredentialsAsync("TG-revoked", TestContext.Current.CancellationToken));
    }

    [Theory]
    [Trait("SPEC", "SPEC-018")]
    [InlineData(200, """{"id":1,"tags":["test_user"],"status":{"site_status":"active","sell":{"allow":true}}}""", true, null)]
    [InlineData(200, """{"id":1,"tags":["test_user"]}""", true, null)]
    [InlineData(200, """{"id":1,"tags":["test_user"],"status":{"site_status":"deactive","sell":{"allow":true}}}""", false, "site_status_deactive")]
    [InlineData(200, """{"id":1,"tags":["test_user"],"status":{"site_status":"active","sell":{"allow":false}}}""", false, "sell_not_allowed")]
    [InlineData(200, """{"id":1,"tags":["normal"],"status":{"site_status":"active","sell":{"allow":true}}}""", false, "live_account_not_allowed")]
    public async Task ChecksSellerWithoutChargingAndClassifiesFailures(int status, string body, bool canCollect, string? reason)
    {
        var handler = new FakeHandler();
        handler.On("GET users/me", status, body);
        var check = await Gateway(handler).CheckSellerAsync("seller-token", TestContext.Current.CancellationToken);
        Assert.Equal(canCollect, check.CanCollect); Assert.Equal(reason, check.Reason);
        // Verificar nunca crea órdenes ni pagos (AC-018-05).
        Assert.All(handler.Requests, x => Assert.StartsWith("GET ", x.Key, StringComparison.Ordinal));
    }

    [Theory]
    [Trait("SPEC", "SPEC-018")]
    [InlineData(401, typeof(GatewayAuthorizationException))]
    [InlineData(503, typeof(GatewayUnavailableException))]
    public async Task SellerCheckSeparatesRevokedAuthorizationFromTemporaryFailures(int status, Type expected)
    {
        var handler = new FakeHandler();
        handler.On("GET users/me", status, "{}");
        var exception = await Record.ExceptionAsync(() => Gateway(handler).CheckSellerAsync("seller-token", TestContext.Current.CancellationToken));
        Assert.IsType(expected, exception);
    }

    /// <summary>Contra el sandbox real: crea una orden, la consulta, la encuentra por su referencia y la cancela.</summary>
    [Fact]
    [Trait("Category", "Sandbox")]
    public async Task SandboxOrderLifecycle()
    {
        if (Environment.GetEnvironmentVariable("TUCUOTA_MP_SANDBOX") != "1") return;
        using var http = new HttpClient { BaseAddress = new Uri("https://api.mercadopago.com/") };
        var gateway = new MercadoPagoGateway(http, new MercadoPagoOptions { PublicBaseUrl = "https://tucuota.example" }, TimeProvider.System);
        var checkoutId = Guid.NewGuid();
        var reference = CheckoutReference.Format(Guid.NewGuid(), checkoutId);
        var request = new GatewayCheckoutRequest(checkoutId, Guid.NewGuid(), Guid.NewGuid(), reference, "ARS",
            [new GatewayCheckoutItem(Guid.NewGuid(), "Cuota de prueba", 1050m)], 1050m, 50m, DateTimeOffset.UtcNow.AddMinutes(60), $"sandbox-{checkoutId:N}", "/portal", "");
        var session = await gateway.CreateCheckoutAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(session.ProviderReference, (await gateway.CreateCheckoutAsync(request, TestContext.Current.CancellationToken)).ProviderReference);
        Assert.Equal(GatewayPaymentState.Open, (await gateway.GetCheckoutStatusAsync(session.ProviderReference, "", TestContext.Current.CancellationToken)).State);
        Assert.Equal(reference, await gateway.FindExternalReferenceAsync("order", session.ProviderReference, TestContext.Current.CancellationToken));
        using var cancel = new HttpRequestMessage(HttpMethod.Post, $"v1/orders/{session.ProviderReference}/cancel");
        cancel.Headers.Add("X-Idempotency-Key", Guid.NewGuid().ToString());
        (await http.SendAsync(cancel, TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();
        Assert.Equal(GatewayPaymentState.Cancelled, (await gateway.GetCheckoutStatusAsync(session.ProviderReference, "", TestContext.Current.CancellationToken)).State);
    }

    private static MercadoPagoGateway Gateway(FakeHandler handler) => new(new HttpClient(handler) { BaseAddress = new Uri("https://api.mercadopago.test/") },
        new MercadoPagoOptions { ClientId = "app-123", ClientSecret = "secret-xyz", PublicBaseUrl = "https://tucuota.example/" }, new FixedTime());

    [GeneratedRegex("^[A-Za-z0-9_-]{1,64}$")]
    private static partial Regex ExternalReferencePattern();

    private sealed class FixedTime : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed record Recorded(string Key, string? Authorization, string? IdempotencyKey, string? Body);

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, (int Status, string Body)> _responses = [];
        public List<Recorded> Requests { get; } = [];
        public void On(string key, int status, string body) => _responses[key] = (status, body);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var key = $"{request.Method} {request.RequestUri!.AbsolutePath.TrimStart('/')}";
            Requests.Add(new Recorded(key, request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("X-Idempotency-Key", out var keys) ? keys.Single() : null,
                request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken)));
            if (!_responses.TryGetValue(key, out var response)) return new HttpResponseMessage(HttpStatusCode.NotFound);
            return new HttpResponseMessage((HttpStatusCode)response.Status) { Content = new StringContent(response.Body, Encoding.UTF8, "application/json") };
        }
    }
}
