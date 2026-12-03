using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Payments.Gateway;
using TuCuota.Worker;

namespace TuCuota.IntegrationTests;

/// <summary>R6.1 — Checkout online contra el simulador del puerto de pasarela (E1–E3).</summary>
public sealed class OnlineCheckoutTests : IAsyncLifetime
{
    private const string Password = "Integration-only-Password-42!";
    private const string WebhookSecret = "integration-only-webhook-secret";
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:18.7-alpine")
        .WithDatabase("tucuota_checkout").WithUsername("postgres").WithPassword("integration-admin-only").Build();
    private readonly MutableTimeProvider _time = new(DateTimeOffset.UtcNow);

    public async ValueTask InitializeAsync()
    {
        await _postgres.StartAsync();
        await using var access = new AccessDbContext(new DbContextOptionsBuilder<AccessDbContext>().UseNpgsql(_postgres.GetConnectionString(),
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "access")).Options, TenantContext.Global());
        await access.Database.MigrateAsync();
    }
    public async ValueTask DisposeAsync() => await _postgres.DisposeAsync();

    [Fact]
    [Trait("SPEC", "SPEC-004;SPEC-005;SPEC-017;SPEC-019")]
    [Trait("AC", "AC-004-01;AC-004-02;AC-004-03;AC-005-06;AC-005-08")]
    public async Task GuardianPaysOnlineOnceAndFailedOrUncertainResultsNeverSettleFees()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory();
        var simulator = factory.Services.GetRequiredService<SimulatedPaymentGateway>();
        var s = await SetUpAsync(factory, ct);
        var guardian = s.Guardian;

        // Detalle previo: el 5% de servicio sólo aplica online y por disciplina (E2, SPEC-017).
        var preview = await PostAsync<PortalPaymentPreviewResponse>(guardian, "/api/portal/payment-preview",
            new PortalPaymentPreviewRequest([s.SofiaFutsalFee, s.TomasFutsalFee]), HttpStatusCode.OK, portal: true);
        Assert.True(preview.OnlinePaymentAvailable); Assert.True(preview.SingleDiscipline);
        Assert.Equal(20000m, preview.Total); Assert.Equal(1000m, preview.ServiceCharge); Assert.Equal(21000m, preview.OnlineTotal);
        var mixed = await PostAsync<PortalPaymentPreviewResponse>(guardian, "/api/portal/payment-preview",
            new PortalPaymentPreviewRequest([s.SofiaFutsalFee, s.SofiaHockeyFee]), HttpStatusCode.OK, portal: true);
        Assert.False(mixed.SingleDiscipline);
        await CheckoutAsync(guardian, "mixed-key-0001", [s.SofiaFutsalFee, s.SofiaHockeyFee], HttpStatusCode.UnprocessableEntity);
        await CheckoutAsync(guardian, "foreign-key-001", [s.ForeignFee], HttpStatusCode.UnprocessableEntity);

        // Creación idempotente con importe congelado y cuota protegida.
        var first = await CheckoutAsync(guardian, "checkout-key-001", [s.SofiaFutsalFee], HttpStatusCode.Created);
        Assert.Equal("Pending", first!.Status); Assert.Equal(10000m, first.FeesTotal); Assert.Equal(500m, first.ServiceCharge); Assert.Equal(10500m, first.Total);
        Assert.StartsWith("/simulador-pago/sim-", first.RedirectUrl, StringComparison.Ordinal);
        Assert.Equal(first.CreatedAt.AddMinutes(60), first.ExpiresAt);
        Assert.Equal(first.Id, (await CheckoutAsync(guardian, "checkout-key-001", [s.SofiaFutsalFee], HttpStatusCode.OK))!.Id);
        await CheckoutAsync(guardian, "checkout-key-001", [s.TomasFutsalFee], HttpStatusCode.Conflict);
        await CheckoutAsync(guardian, "checkout-key-002", [s.SofiaFutsalFee, s.TomasFutsalFee], HttpStatusCode.Conflict);
        // SPEC-019: mientras el checkout siga abierto, el club tampoco cobra esa cuota por fuera.
        await ExternalAsync(s.FutsalAdmin, "external-key-01", s.SofiaFutsalFee, 10000m, HttpStatusCode.Conflict);

        // Rechazo: libera la cuota sin cancelarla.
        Resolve(simulator, first, GatewayPaymentState.Rejected);
        var rejected = await GetAsync(guardian, first.Id);
        Assert.Equal("Rejected", rejected.Status); Assert.Null(rejected.PaymentId); Assert.Null(rejected.RedirectUrl);
        Assert.Equal("Pending", await FeeStatusAsync(s.SofiaFutsalFee, ct));

        // Vencimiento: un tiempo interno no cancela; sólo el resultado de la pasarela libera la cuota.
        var second = (await CheckoutAsync(guardian, "checkout-key-003", [s.SofiaFutsalFee], HttpStatusCode.Created))!;
        _time.Advance(TimeSpan.FromMinutes(20));
        Assert.Equal("Pending", (await GetAsync(guardian, second.Id)).Status);
        simulator.Unavailable = true;
        var unreachable = await GetAsync(guardian, second.Id);
        Assert.Equal("Pending", unreachable.Status);
        simulator.Unavailable = false;
        _time.Advance(TimeSpan.FromMinutes(20));
        Assert.Equal("Pending", (await GetAsync(guardian, second.Id)).Status);
        _time.Advance(TimeSpan.FromMinutes(21));
        Assert.Equal("Expired", (await GetAsync(guardian, second.Id)).Status);

        // Aprobación: imputación única aunque se consulte varias veces en paralelo.
        var third = (await CheckoutAsync(guardian, "checkout-key-004", [s.SofiaFutsalFee, s.TomasFutsalFee], HttpStatusCode.Created))!;
        using (var payer = Client(factory))
            await SendAsync(payer, HttpMethod.Post, $"/api/dev/gateway-simulator/{Reference(third)}", new ResolveSimulatedCheckoutRequest("approve", null), HttpStatusCode.OK);
        var concurrent = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => GetAsync(guardian, third.Id)));
        Assert.All(concurrent, x => Assert.True(x.Status is "Approved" or "Pending"));
        var approved = await GetAsync(guardian, third.Id);
        Assert.Equal("Approved", approved.Status); Assert.NotNull(approved.PaymentId);
        Assert.Equal("Paid", await FeeStatusAsync(s.SofiaFutsalFee, ct)); Assert.Equal("Paid", await FeeStatusAsync(s.TomasFutsalFee, ct));
        var payments = (await s.FutsalAdmin.GetFromJsonAsync<List<PaymentResponse>>("/api/payments", ct))!;
        var online = Assert.Single(payments, x => x.Origin == "Gateway");
        Assert.Equal(20000m, online.Amount); Assert.Equal("Simulator", online.Method); Assert.Equal(2, online.Allocations.Count);
        Assert.Equal(approved.PaymentId, online.Id);
        // La reversión manual de R5 no aplica a pagos online.
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, $"/api/payments/{online.Id}/reverse", new ReversePaymentRequest("no corresponde"), HttpStatusCode.UnprocessableEntity);
        var dashboard = (await s.Delegate.GetFromJsonAsync<FinancialDashboardResponse>("/api/reporting/dashboard", ct))!;
        Assert.Equal(20000m, dashboard.Totals.CollectedOnline); Assert.Equal(0m, dashboard.Totals.CollectedExternal);
        Assert.Equal(2L, await ScalarAsync("""SELECT count(*) FROM commercial.counted_payments""", ct));
        await CheckoutAsync(guardian, "checkout-key-005", [s.SofiaFutsalFee], HttpStatusCode.UnprocessableEntity);

        // Importe distinto al congelado: queda incierto, sin imputar y con la cuota protegida (SPEC-019).
        var fourth = (await CheckoutAsync(guardian, "checkout-key-006", [s.SofiaHockeyFee], HttpStatusCode.Created))!;
        Assert.Equal(8400m, fourth.Total);
        Resolve(simulator, fourth, GatewayPaymentState.Approved, 8000m);
        var uncertain = await GetAsync(guardian, fourth.Id);
        Assert.Equal("Uncertain", uncertain.Status); Assert.Equal("approved_amount_mismatch", uncertain.StatusDetail); Assert.Null(uncertain.PaymentId);
        Assert.Equal("Pending", await FeeStatusAsync(s.SofiaHockeyFee, ct));
        await ExternalAsync(s.HockeyAdmin, "external-key-02", s.SofiaHockeyFee, 8000m, HttpStatusCode.Conflict);
        await CheckoutAsync(guardian, "checkout-key-007", [s.SofiaHockeyFee], HttpStatusCode.Conflict);

        // Pasarela caída al crear: no hubo enlace de pago, así que el checkout falla y libera la cuota.
        await ExternalAsync(s.FutsalAdmin, "external-key-03", s.LucasFutsalFee, 10000m, HttpStatusCode.Created);
        simulator.Unavailable = true;
        var down = await SendAsync(guardian, HttpMethod.Post, "/api/portal/checkouts", new CreatePortalCheckoutRequest([s.LucasHockeyFee]),
            HttpStatusCode.ServiceUnavailable, portal: true, idempotencyKey: "checkout-key-008");
        Assert.Contains("gateway_unavailable", await down.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        simulator.Unavailable = false;
        Assert.Equal("Pending", (await CheckoutAsync(guardian, "checkout-key-009", [s.LucasHockeyFee], HttpStatusCode.Created))!.Status);

        // El historial del responsable conserva cada intento; los estados finales no se reescriben en la base.
        var history = (await guardian.GetFromJsonAsync<List<OnlineCheckoutResponse>>("/api/portal/checkouts", ct))!;
        Assert.Equal(["Approved", "Expired", "Failed", "Pending", "Rejected", "Uncertain"], history.Select(x => x.Status).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(HttpStatusCode.NotFound, (await guardian.GetAsync($"/api/portal/checkouts/{Guid.NewGuid()}", ct)).StatusCode);
        await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync($"""UPDATE payments.checkouts SET "Status" = 'Pending' WHERE "Id" = '{approved.Id}' RETURNING 1""", ct));
        await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync($"""UPDATE payments.checkout_items SET "HoldActive" = true WHERE "CheckoutId" = '{rejected.Id}' RETURNING 1""", ct));
    }

    [Fact]
    [Trait("SPEC", "SPEC-017")]
    public async Task DisciplineAdministratorSeesEstimatedNetWithConfiguredGatewayRate()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory();
        var s = await SetUpAsync(factory, ct);
        var estimate = (await s.FutsalAdmin.GetFromJsonAsync<OnlineNetEstimateResponse>("/api/payments/online-estimate?amount=20000", ct))!;
        Assert.Equal(1000m, estimate.ServiceCharge); Assert.Equal(21000m, estimate.PayerTotal); Assert.Null(estimate.EstimatedNet);

        await SendAsync(s.FutsalAdmin, HttpMethod.Post, "/api/payments/gateway-cost-rates", new SetGatewayCostRateRequest("Simulator", 0.0761m, null), HttpStatusCode.Forbidden);
        await SendAsync(s.Super, HttpMethod.Post, "/api/payments/gateway-cost-rates", new SetGatewayCostRateRequest("Simulator", 0.6m, null), HttpStatusCode.BadRequest);
        await SendAsync(s.Super, HttpMethod.Post, "/api/payments/gateway-cost-rates", new SetGatewayCostRateRequest("Simulator", 0.0761m, "tasa de prueba"), HttpStatusCode.Created);
        _time.Advance(TimeSpan.FromSeconds(1));
        estimate = (await s.FutsalAdmin.GetFromJsonAsync<OnlineNetEstimateResponse>("/api/payments/online-estimate?amount=20000", ct))!;
        Assert.Equal(0.0761m, estimate.GatewayRate); Assert.Equal(1598.10m, estimate.EstimatedGatewayCost); Assert.Equal(18401.90m, estimate.EstimatedNet);
        Assert.Single((await s.Super.GetFromJsonAsync<List<GatewayCostRateResponse>>("/api/payments/gateway-cost-rates", ct))!);
        Assert.Equal(HttpStatusCode.BadRequest, (await s.FutsalAdmin.GetAsync("/api/payments/online-estimate?amount=-1", ct)).StatusCode);
    }

    [Fact]
    [Trait("SPEC", "SPEC-004;SPEC-013;SPEC-019")]
    [Trait("ADR", "ADR-0011")]
    public async Task SignedWebhooksAndSweepSettleWithoutGuardianPollingAndNotifyOnce()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory();
        var simulator = factory.Services.GetRequiredService<SimulatedPaymentGateway>();
        var processor = factory.Services.GetRequiredService<TuCuota.Api.Payments.GatewayProcessor>();
        var mailbox = (TuCuota.Api.Portal.TestEmailMailbox)factory.Services.GetRequiredService<TuCuota.Api.Portal.IEmailDelivery>();
        var s = await SetUpAsync(factory, ct);
        using var provider = Client(factory);

        // Aprobación notificada por webhook: el responsable cerró la pantalla y nunca vuelve a consultar.
        var first = (await CheckoutAsync(s.Guardian, "webhook-key-001", [s.SofiaFutsalFee], HttpStatusCode.Created))!;
        Resolve(simulator, first, GatewayPaymentState.Approved);
        var notification = simulator.BuildNotification(Reference(first))!;
        Assert.Equal(HttpStatusCode.OK, (await DeliverAsync(provider, "simulator", notification)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await DeliverAsync(provider, "simulator", notification)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await DeliverAsync(provider, "simulator", notification with { Signature = notification.Signature[..^2] + "00" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await DeliverAsync(provider, "simulator", notification with { RequestId = Guid.NewGuid().ToString() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await DeliverAsync(provider, "simulator", notification, bodyDataId: "otro-pago")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeliverAsync(provider, "mercadopago", notification)).StatusCode);
        Assert.Equal(1L, await ScalarAsync("""SELECT count(*) FROM payments.gateway_inbox""", ct));
        Assert.Equal("Pending", await FeeStatusAsync(s.SofiaFutsalFee, ct));

        var run = await processor.RunOnceAsync(ct);
        Assert.Equal(1, run.InboxProcessed); Assert.Equal(1, run.OutboxDispatched);
        Assert.Equal("Paid", await FeeStatusAsync(s.SofiaFutsalFee, ct));
        Assert.Equal("Approved", await CheckoutStatusAsync(first.Id, ct));
        var notice = Assert.Single(mailbox.Messages, x => x.Type == "payment.online.approved");
        Assert.Equal("ana@example.test", notice.To);
        run = await processor.RunOnceAsync(ct);
        Assert.Equal(new TuCuota.Api.Payments.GatewayProcessorRun(0, 0, 0, 0, 0, 0), run);
        Assert.Single(mailbox.Messages, x => x.Type == "payment.online.approved");

        // Pasarela caída al procesar: el evento se reintenta con espera y el estado no cambia mientras tanto.
        var second = (await CheckoutAsync(s.Guardian, "webhook-key-002", [s.TomasFutsalFee], HttpStatusCode.Created))!;
        Resolve(simulator, second, GatewayPaymentState.Approved);
        Assert.Equal(HttpStatusCode.OK, (await DeliverAsync(provider, "simulator", simulator.BuildNotification(Reference(second))!)).StatusCode);
        simulator.Unavailable = true;
        Assert.Equal(1, (await processor.RunOnceAsync(ct)).InboxRetried);
        Assert.Equal("Pending", await CheckoutStatusAsync(second.Id, ct));
        simulator.Unavailable = false;
        Assert.Equal(0, (await processor.RunOnceAsync(ct)).InboxProcessed);
        _time.Advance(TimeSpan.FromSeconds(20));
        Assert.Equal(1, (await processor.RunOnceAsync(ct)).InboxProcessed);
        Assert.Equal("Approved", await CheckoutStatusAsync(second.Id, ct));

        // Webhook perdido: el barrido consulta los checkouts abiertos sin consultas recientes.
        var third = (await CheckoutAsync(s.Guardian, "webhook-key-003", [s.SofiaHockeyFee], HttpStatusCode.Created))!;
        Resolve(simulator, third, GatewayPaymentState.Rejected);
        Assert.Equal(0, (await processor.RunOnceAsync(ct)).Swept);
        _time.Advance(TimeSpan.FromMinutes(3));
        Assert.Equal(1, (await processor.RunOnceAsync(ct)).Swept);
        Assert.Equal("Rejected", await CheckoutStatusAsync(third.Id, ct));

        // Un pago que la pasarela no asocia a TuCuota se conserva como ignorado.
        var requestId = Guid.NewGuid().ToString();
        var foreign = new GatewayNotification("n-1", "payment", "payment.created", "999999", requestId, WebhookSignature.Sign(WebhookSecret, "999999", requestId, "1764790000000"));
        Assert.Equal(HttpStatusCode.OK, (await DeliverAsync(provider, "simulator", foreign)).StatusCode);
        Assert.Equal(1, (await processor.RunOnceAsync(ct)).InboxIgnored);
        Assert.Equal(2L, await ScalarAsync("""SELECT count(*) FROM payments.payments WHERE "Origin" = 'Gateway'""", ct));
        Assert.Equal(2, mailbox.Messages.Count(x => x.Type == "payment.online.approved"));
    }

    private static async Task<HttpResponseMessage> DeliverAsync(HttpClient client, string provider, GatewayNotification notification, string? bodyDataId = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/payments/webhooks/{provider}?data.id={Uri.EscapeDataString(notification.DataId)}&type={notification.Type}")
        {
            Content = JsonContent.Create(new { id = notification.NotificationId, type = notification.Type, action = notification.Action, data = new { id = bodyDataId ?? notification.DataId } }),
        };
        request.Headers.Add("x-signature", notification.Signature); request.Headers.Add("x-request-id", notification.RequestId);
        return await client.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private async Task<string> CheckoutStatusAsync(Guid id, CancellationToken ct) =>
        (string)(await ScalarAsync($"""SELECT "Status" FROM payments.checkouts WHERE "Id" = '{id}'""", ct))!;

    private sealed record Scenario(HttpClient Super, HttpClient Delegate, HttpClient FutsalAdmin, HttpClient HockeyAdmin, HttpClient Guardian,
        Guid SofiaFutsalFee, Guid TomasFutsalFee, Guid SofiaHockeyFee, Guid LucasFutsalFee, Guid LucasHockeyFee, Guid ForeignFee);

    private static async Task<Scenario> SetUpAsync(WebApplicationFactory<Program> factory, CancellationToken ct)
    {
        var mailbox = (TuCuota.Api.Portal.TestEmailMailbox)factory.Services.GetRequiredService<TuCuota.Api.Portal.IEmailDelivery>();
        var super = Client(factory); await LoginAsync(super, "admin@example.test", null);
        var club = await PostAsync<ClubResponse>(super, "/api/clubs", new CreateClubRequest("Club Online", "club-online"));
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/delegates/first", new CreateFirstDelegateRequest("delegate-online@example.test", Password), HttpStatusCode.Created);
        var clubDelegate = Client(factory); await LoginAsync(clubDelegate, "delegate-online@example.test", "club-online");
        var futsal = await PostAsync<DisciplineResponse>(clubDelegate, "/api/tenant/disciplines", new CreateDisciplineRequest("Futsal", "futsal"));
        var hockey = await PostAsync<DisciplineResponse>(clubDelegate, "/api/tenant/disciplines", new CreateDisciplineRequest("Hockey", "hockey"));
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/disciplines/{futsal.Id}/administrators/first",
            new CreateFirstDisciplineAdministratorRequest("futsal-online@example.test", Password), HttpStatusCode.Created);
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/disciplines/{hockey.Id}/administrators/first",
            new CreateFirstDisciplineAdministratorRequest("hockey-online@example.test", Password), HttpStatusCode.Created);
        var futsalAdmin = Client(factory); await LoginAsync(futsalAdmin, "futsal-online@example.test", "club-online");
        var hockeyAdmin = Client(factory); await LoginAsync(hockeyAdmin, "hockey-online@example.test", "club-online");
        // Contrato comercial del club para observar el conteo por cuota (AC-005-06).
        await SendAsync(super, HttpMethod.Post, $"/api/clubs/{club.Id}/commercial/contracts",
            new CreateCommercialContractRequest(null, "Club Online", new DateOnly(2026, 12, 1), null, new ContractConditionsDto(10, "FixedMonthly", 1000m), null), HttpStatusCode.Created);

        var futsalCategory = await PostAsync<SportsCategoryResponse>(futsalAdmin, "/api/sports/categories", new CreateSportsCategoryRequest("Primera"));
        var hockeyCategory = await PostAsync<SportsCategoryResponse>(hockeyAdmin, "/api/sports/categories", new CreateSportsCategoryRequest("Damas"));
        var sofiaFutsal = await PostAsync<PlayerEnrollmentResponse>(futsalAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40111222", "Sofía", "Pérez", futsalCategory.Id));
        var tomasFutsal = await PostAsync<PlayerEnrollmentResponse>(futsalAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40333444", "Tomás", "Pérez", futsalCategory.Id));
        var lucasFutsal = await PostAsync<PlayerEnrollmentResponse>(futsalAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40777888", "Lucas", "Pérez", futsalCategory.Id));
        var otherFutsal = await PostAsync<PlayerEnrollmentResponse>(futsalAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40555666", "Lucía", "Gómez", futsalCategory.Id));
        var sofiaHockey = await PostAsync<PlayerEnrollmentResponse>(hockeyAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40111222", "Sofía", "Pérez", hockeyCategory.Id));
        var lucasHockey = await PostAsync<PlayerEnrollmentResponse>(hockeyAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40777888", "Lucas", "Pérez", hockeyCategory.Id));
        foreach (var (admin, category, amount) in new[] { (futsalAdmin, futsalCategory, 10000m), (hockeyAdmin, hockeyCategory, 8000m) })
        {
            await SendAsync(admin, HttpMethod.Put, "/api/billing/configuration", new UpdateBillingConfigurationRequest(3, 10, 0), HttpStatusCode.OK);
            await SendAsync(admin, HttpMethod.Put, $"/api/billing/categories/{category.Id}/price", new UpdateCategoryPriceRequest(amount), HttpStatusCode.OK);
        }
        await new BillingGenerationCoordinator(factory.Services.GetRequiredService<IServiceScopeFactory>(),
            new FixedTimeProvider(new DateTimeOffset(2027, 1, 3, 6, 0, 0, TimeSpan.Zero)), NullLogger<BillingGenerationCoordinator>.Instance).ScanAsync(ct);
        var futsalFees = (await futsalAdmin.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!;
        var hockeyFees = (await hockeyAdmin.GetFromJsonAsync<List<FeeResponse>>("/api/billing/fees", ct))!;
        Guid FeeOf(List<FeeResponse> fees, PlayerEnrollmentResponse e) => fees.Single(x => x.EnrollmentId == e.EnrollmentId).Id;

        foreach (var e in new[] { sofiaFutsal, tomasFutsal, lucasFutsal })
            await PostAsync<GuardianLinkResponse>(futsalAdmin, "/api/sports/guardian-links", new CreateGuardianLinkRequest(e.EnrollmentId, "Ana Pérez", "ana@example.test"));
        foreach (var e in new[] { sofiaHockey, lucasHockey })
            await PostAsync<GuardianLinkResponse>(hockeyAdmin, "/api/sports/guardian-links", new CreateGuardianLinkRequest(e.EnrollmentId, "Ana Pérez", "ana@example.test"));
        var guardian = Client(factory);
        var start = await PostAsync<PortalAccessStartResponse>(guardian, "/api/portal/access/start", new PortalAccessStartRequest("club-online", "40111222"), HttpStatusCode.OK);
        var challenge = await PostAsync<PortalCodeResponse>(guardian, "/api/portal/access/code", new PortalCodeRequest("club-online", "40111222", start.Destinations.Single().Id), HttpStatusCode.Accepted);
        await PostAsync<PortalMeResponse>(guardian, "/api/portal/access/verify", new PortalVerifyRequest("club-online", challenge.ChallengeId, mailbox.Messages[0].Code!), HttpStatusCode.OK);
        return new Scenario(super, clubDelegate, futsalAdmin, hockeyAdmin, guardian, FeeOf(futsalFees, sofiaFutsal), FeeOf(futsalFees, tomasFutsal),
            FeeOf(hockeyFees, sofiaHockey), FeeOf(futsalFees, lucasFutsal), FeeOf(hockeyFees, lucasHockey), FeeOf(futsalFees, otherFutsal));
    }

    private static string Reference(OnlineCheckoutResponse checkout) => checkout.RedirectUrl!.Split('/').Last();

    private static void Resolve(SimulatedPaymentGateway simulator, OnlineCheckoutResponse checkout, GatewayPaymentState state, decimal? amount = null) =>
        Assert.True(simulator.Resolve(Reference(checkout), state, amount));

    private static async Task<OnlineCheckoutResponse> GetAsync(HttpClient guardian, Guid id) =>
        (await guardian.GetFromJsonAsync<OnlineCheckoutResponse>($"/api/portal/checkouts/{id}", TestContext.Current.CancellationToken))!;

    private static async Task<OnlineCheckoutResponse?> CheckoutAsync(HttpClient guardian, string key, Guid[] fees, HttpStatusCode expected)
    {
        var response = await SendAsync(guardian, HttpMethod.Post, "/api/portal/checkouts", new CreatePortalCheckoutRequest(fees), expected, portal: true, idempotencyKey: key);
        return expected is HttpStatusCode.Created or HttpStatusCode.OK
            ? await response.Content.ReadFromJsonAsync<OnlineCheckoutResponse>(TestContext.Current.CancellationToken) : null;
    }

    private static async Task ExternalAsync(HttpClient admin, string key, Guid fee, decimal amount, HttpStatusCode expected)
    {
        var paidOn = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires")).DateTime);
        await SendAsync(admin, HttpMethod.Post, "/api/payments/external", new RegisterExternalPaymentRequest([fee], "Cash", null, paidOn, amount, null), expected, idempotencyKey: key);
    }

    private async Task<string> FeeStatusAsync(Guid feeId, CancellationToken ct) =>
        (string)(await ScalarAsync($"""SELECT "Status" FROM billing.fees WHERE "Id" = '{feeId}'""", ct))!;

    private async Task<object?> ScalarAsync(string sql, CancellationToken ct)
    {
        await using var connection = new NpgsqlConnection(_postgres.GetConnectionString());
        await connection.OpenAsync(ct);
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(ct);
    }

    private WebApplicationFactory<Program> CreateFactory() => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        builder.UseSetting("ConnectionStrings:PostgreSql", _postgres.GetConnectionString());
        builder.UseSetting("TuCuota:DevelopmentAdministrator:Email", "admin@example.test");
        builder.UseSetting("TuCuota:DevelopmentAdministrator:Password", Password);
        builder.UseSetting("TuCuota:ApplyDevelopmentMigrations", "true"); builder.UseEnvironment("Development");
        builder.UseSetting("TuCuota:Payments:Gateway", "Simulator");
        builder.UseSetting("TuCuota:Payments:WebhookSecret", WebhookSecret);
        builder.UseSetting("TuCuota:Payments:BackgroundProcessing", "false");
        builder.ConfigureTestServices(services => { services.RemoveAll<TimeProvider>(); services.AddSingleton<TimeProvider>(_time); });
    });
    private static HttpClient Client(WebApplicationFactory<Program> factory) => factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

    private static async Task LoginAsync(HttpClient client, string email, string? clubSlug) =>
        await SendAsync(client, HttpMethod.Post, "/api/auth/session", new LoginRequest(email, Password, clubSlug), HttpStatusCode.OK);

    private static async Task<T> PostAsync<T>(HttpClient client, string path, object body, HttpStatusCode expected = HttpStatusCode.Created, bool portal = false)
    {
        var response = await SendAsync(client, HttpMethod.Post, path, body, expected, portal);
        return (await response.Content.ReadFromJsonAsync<T>(TestContext.Current.CancellationToken))!;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object? body, HttpStatusCode expected,
        bool portal = false, string? idempotencyKey = null)
    {
        var ct = TestContext.Current.CancellationToken;
        var token = (await client.GetFromJsonAsync<AntiforgeryTokenResponse>(portal ? "/api/portal/antiforgery" : "/api/auth/antiforgery", ct))!;
        using var request = new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, body.GetType()) };
        request.Headers.Add(token.HeaderName, token.Token);
        if (idempotencyKey is not null) request.Headers.Add("Idempotency-Key", idempotencyKey);
        var response = await client.SendAsync(request, ct);
        if (response.StatusCode != expected)
            Assert.Fail($"{method} {path}: expected {expected}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync(ct)}");
        return response;
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class MutableTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private DateTimeOffset _now = start;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan by) => _now += by;
    }
}
