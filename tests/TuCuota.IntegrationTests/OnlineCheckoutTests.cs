using System.Net;
using System.Text;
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
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Payments.Gateway;
using TuCuota.Worker;

namespace TuCuota.IntegrationTests;

/// <summary>R6.1 — Checkout online contra el simulador del puerto de pasarela (E1–E3).</summary>
public sealed class OnlineCheckoutTests : IAsyncLifetime
{
    private const string Password = "Integration-only-Password-42!";
    private const string WebhookSecret = "integration-only-webhook-secret";
    private const string EvidenceBucket = "tucuota-evidence";
    private const string EvidenceAccessKey = "integration-only-access";
    private const string EvidenceSecretKey = "integration-only-secret-key";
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
    [Trait("SPEC", "SPEC-017;SPEC-019")]
    public async Task GuardianPaysWithQrOnlyWhereTheDisciplineConfiguredItsPointOfSale()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory();
        var s = await SetUpAsync(factory, ct);
        var guardian = s.Guardian;

        // Sin sucursal y caja dadas de alta, la disciplina cobra sólo por la página de la pasarela.
        var before = await PostAsync<PortalPaymentPreviewResponse>(guardian, "/api/portal/payment-preview",
            new PortalPaymentPreviewRequest([s.SofiaFutsalFee]), HttpStatusCode.OK, portal: true);
        Assert.True(before.OnlinePaymentAvailable); Assert.False(before.QrPaymentAvailable);
        var notConfigured = await SendAsync(guardian, HttpMethod.Post, "/api/portal/checkouts", new CreatePortalCheckoutRequest([s.SofiaFutsalFee], "Qr"),
            HttpStatusCode.UnprocessableEntity, portal: true, idempotencyKey: "qr-key-0001");
        Assert.Contains("qr_not_configured", await notConfigured.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.Equal("Pending", await FeeStatusAsync(s.SofiaFutsalFee, ct));
        await SendAsync(guardian, HttpMethod.Post, "/api/portal/checkouts", new CreatePortalCheckoutRequest([s.SofiaFutsalFee], "Efectivo"),
            HttpStatusCode.BadRequest, portal: true, idempotencyKey: "qr-key-0002");

        // Domicilio obligatorio; sólo el administrador de la disciplina da de alta la caja, y queda auditado.
        var invalid = await SendAsync(s.FutsalAdmin, HttpMethod.Post, "/api/payments/connection/qr", new ConfigureQrRequest("Futsal", "", "123", "Rosario", "Santa Fe"),
            HttpStatusCode.BadRequest);
        Assert.Contains("streetName", await invalid.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        await SendAsync(s.Delegate, HttpMethod.Post, "/api/payments/connection/qr", new ConfigureQrRequest("Futsal", "Mitre", "123", "Rosario", "Santa Fe"),
            HttpStatusCode.Forbidden);
        var configured = await PostAsync<GatewayConnectionStatusResponse>(s.FutsalAdmin, "/api/payments/connection/qr",
            new ConfigureQrRequest("Futsal", "Mitre", "123", "Rosario", "Santa Fe"), HttpStatusCode.OK);
        Assert.True(configured.Active!.QrEnabled); Assert.Equal("Mitre 123, Rosario, Santa Fe", configured.Active.QrAddress);
        Assert.Equal(1L, await ScalarAsync("""SELECT count(*) FROM payments.audit_events WHERE "Action" = 'payment.connection.qr_configured'""", ct));
        // Repetir el alta reutiliza los mismos identificadores externos.
        var again = await PostAsync<GatewayConnectionStatusResponse>(s.FutsalAdmin, "/api/payments/connection/qr",
            new ConfigureQrRequest("Futsal", "Mitre", "125", "Rosario", "Santa Fe"), HttpStatusCode.OK);
        Assert.Equal("Mitre 125, Rosario, Santa Fe", again.Active!.QrAddress);
        Assert.Equal(1L, await ScalarAsync("""SELECT count(DISTINCT "QrPosExternalId") FROM payments.connections WHERE "QrPosExternalId" IS NOT NULL""", ct));

        // QR único por pago, mismo 5% y vencimiento de 60 minutos; la clave idempotente no se reutiliza con otro canal.
        var after = await PostAsync<PortalPaymentPreviewResponse>(guardian, "/api/portal/payment-preview",
            new PortalPaymentPreviewRequest([s.SofiaFutsalFee]), HttpStatusCode.OK, portal: true);
        Assert.True(after.QrPaymentAvailable);
        var hockeyPreview = await PostAsync<PortalPaymentPreviewResponse>(guardian, "/api/portal/payment-preview",
            new PortalPaymentPreviewRequest([s.SofiaHockeyFee]), HttpStatusCode.OK, portal: true);
        Assert.False(hockeyPreview.QrPaymentAvailable);
        var created = await SendAsync(guardian, HttpMethod.Post, "/api/portal/checkouts", new CreatePortalCheckoutRequest([s.SofiaFutsalFee], "Qr"),
            HttpStatusCode.Created, portal: true, idempotencyKey: "qr-key-0003");
        var qr = (await created.Content.ReadFromJsonAsync<OnlineCheckoutResponse>(ct))!;
        Assert.Equal("Qr", qr.Channel); Assert.Equal("Pending", qr.Status); Assert.Equal(10500m, qr.Total);
        Assert.Equal(qr.CreatedAt.AddMinutes(60), qr.ExpiresAt);
        Assert.StartsWith(SimulatedPaymentGateway.QrPrefix, qr.QrData, StringComparison.Ordinal);
        await SendAsync(guardian, HttpMethod.Post, "/api/portal/checkouts", new CreatePortalCheckoutRequest([s.SofiaFutsalFee]),
            HttpStatusCode.Conflict, portal: true, idempotencyKey: "qr-key-0003");
        var replay = await SendAsync(guardian, HttpMethod.Post, "/api/portal/checkouts", new CreatePortalCheckoutRequest([s.SofiaFutsalFee], "Qr"),
            HttpStatusCode.OK, portal: true, idempotencyKey: "qr-key-0003");
        Assert.Equal(qr.QrData, (await replay.Content.ReadFromJsonAsync<OnlineCheckoutResponse>(ct))!.QrData);

        // Escanear y pagar: la cuota se imputa igual que en la página de la pasarela, y el QR deja de mostrarse.
        using (var payer = Client(factory))
            await SendAsync(payer, HttpMethod.Post, $"/api/dev/gateway-simulator/{Reference(qr)}", new ResolveSimulatedCheckoutRequest("approve", null), HttpStatusCode.OK);
        var paid = await GetAsync(guardian, qr.Id);
        Assert.Equal("Approved", paid.Status); Assert.NotNull(paid.PaymentId); Assert.Null(paid.QrData);
        Assert.Equal("Paid", await FeeStatusAsync(s.SofiaFutsalFee, ct));
    }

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

    [Fact]
    [Trait("SPEC", "SPEC-017;SPEC-019")]
    [Trait("AC", "AC-004-01;AC-004-03")]
    public async Task EachDisciplineLinksItsReceivingAccountWithOtpAndOAuthAndStopsChargingWhenUnauthorized()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory();
        var simulator = factory.Services.GetRequiredService<SimulatedPaymentGateway>();
        var processor = factory.Services.GetRequiredService<TuCuota.Api.Payments.GatewayProcessor>();
        var mailbox = (TuCuota.Api.Portal.TestEmailMailbox)factory.Services.GetRequiredService<TuCuota.Api.Portal.IEmailDelivery>();
        var s = await SetUpAsync(factory, ct);

        // Cuenta vigente visible para la disciplina, sin tokens; los tokens quedan cifrados en la base (E6).
        var futsal = (await s.FutsalAdmin.GetFromJsonAsync<GatewayConnectionStatusResponse>("/api/payments/connection", ct))!;
        Assert.True(futsal.Operational); Assert.True(futsal.CanManage); Assert.Equal("seller-futsal", futsal.Active!.SellerAccountId);
        Assert.Equal("s***@example.test", futsal.Active.SellerLabel);
        Assert.True((futsal.Active.TokenExpiresAt - _time.GetUtcNow().AddDays(180)).Duration() < TimeSpan.FromMilliseconds(1));
        Assert.Equal(0L, await ScalarAsync("""SELECT count(*) FROM payments.connections WHERE "EncryptedAccessToken" LIKE 'simtoken-%' OR "EncryptedRefreshToken" LIKE 'simrefresh-%'""", ct));
        Assert.Contains(mailbox.Messages, x => x.Type == "payment.connection.security" && x.To == "futsal-online@example.test");
        Assert.Contains(mailbox.Messages, x => x.Type == "payment.connection.security" && x.To == "admin@example.test");
        // El delegado del club no administra la cuenta de una disciplina.
        Assert.Equal(HttpStatusCode.Forbidden, (await s.Delegate.GetAsync("/api/payments/connection", ct)).StatusCode);

        // E4: OTP de 6 dígitos, un solo uso, 5 intentos.
        _time.Advance(TimeSpan.FromSeconds(61));
        var started = await PostAsync<StartGatewayConnectionResponse>(s.FutsalAdmin, "/api/payments/connection/challenges", new { }, HttpStatusCode.Accepted);
        Assert.Equal("f***@example.test", started.MaskedEmail);
        var code = mailbox.Messages.First(x => x.Type == "payment.connection.code" && x.To == "futsal-online@example.test").Code!;
        var wrong = code == "000000" ? "111111" : "000000";
        for (var i = 0; i < 5; i++)
            await SendAsync(s.FutsalAdmin, HttpMethod.Post, "/api/payments/connection/verify", new VerifyGatewayConnectionRequest(started.ChallengeId, wrong), HttpStatusCode.BadRequest);
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, "/api/payments/connection/verify", new VerifyGatewayConnectionRequest(started.ChallengeId, code), HttpStatusCode.BadRequest);
        // Otro administrador no puede usar el desafío ajeno.
        await SendAsync(s.HockeyAdmin, HttpMethod.Post, "/api/payments/connection/verify", new VerifyGatewayConnectionRequest(started.ChallengeId, code), HttpStatusCode.BadRequest);

        // Retornos OAuth inválidos: rechazo en la pasarela, estado adulterado o de otro administrador, retorno repetido. Nada cambia.
        _time.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal("connection_error=authorization_denied", await LinkAsync(factory, s.FutsalAdmin, "futsal-online@example.test", "seller-x", deny: true));
        _time.Advance(TimeSpan.FromSeconds(61));
        var authorization = System.Web.HttpUtility.ParseQueryString((await AuthorizationUrlAsync(factory, s.FutsalAdmin, "futsal-online@example.test")).Query);
        var callback = new Uri((await PostAsync<SimulatedAuthorizeResponse>(s.FutsalAdmin, "/api/dev/gateway-simulator/oauth/authorize",
            new SimulatedAuthorizeRequest(authorization["state"], authorization["redirect_uri"], "seller-futsal", "seller-futsal@example.test"), HttpStatusCode.OK)).RedirectUrl);
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, "/api/dev/gateway-simulator/oauth/authorize",
            new SimulatedAuthorizeRequest(authorization["state"], "https://attacker.example/cb", "seller-futsal", null), HttpStatusCode.BadRequest);
        Assert.Equal("connection_error=invalid_state", await CallbackAsync(s.HockeyAdmin, callback));
        Assert.Equal("connection_error=invalid_state", await CallbackAsync(s.FutsalAdmin, new Uri(callback.ToString().Replace("state=", "state=x", StringComparison.Ordinal))));
        Assert.Equal("connection=linked", await CallbackAsync(s.FutsalAdmin, callback));
        Assert.Equal("connection_error=invalid_state", await CallbackAsync(s.FutsalAdmin, callback));

        // Un checkout iniciado conserva su cuenta aunque la disciplina la cambie (SPEC-017).
        var before = (await CheckoutAsync(s.Guardian, "connection-key-01", [s.SofiaFutsalFee], HttpStatusCode.Created))!;
        _time.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal("connection=linked", await LinkAsync(factory, s.FutsalAdmin, "futsal-online@example.test", "seller-futsal-2"));
        futsal = (await s.FutsalAdmin.GetFromJsonAsync<GatewayConnectionStatusResponse>("/api/payments/connection", ct))!;
        Assert.Equal("seller-futsal-2", futsal.Active!.SellerAccountId);
        Assert.Equal(3, futsal.History.Count); Assert.Equal(2, futsal.History.Count(x => x.Status == "Replaced"));
        Assert.Contains(mailbox.Messages, x => x.Type == "payment.connection.security" && x.Body.Contains("ahora s***@example.test", StringComparison.Ordinal));
        Resolve(simulator, before, GatewayPaymentState.Approved);
        Assert.Equal("Approved", (await GetAsync(s.Guardian, before.Id)).Status);
        var after = (await CheckoutAsync(s.Guardian, "connection-key-02", [s.TomasFutsalFee], HttpStatusCode.Created))!;
        Assert.Equal(futsal.Active.Id, await ScalarAsync($"""SELECT "ConnectionId" FROM payments.checkouts WHERE "Id" = '{after.Id}'""", ct));
        Assert.NotEqual(futsal.Active.Id, await ScalarAsync($"""SELECT "ConnectionId" FROM payments.checkouts WHERE "Id" = '{before.Id}'""", ct));

        // Desvinculación por el administrador: la disciplina deja de iniciar cobros; el pago en curso sigue y se resuelve.
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, "/api/payments/connection/revoke", new RevokeGatewayConnectionRequest("x"), HttpStatusCode.BadRequest);
        var revoked = await PostAsync<GatewayConnectionStatusResponse>(s.FutsalAdmin, "/api/payments/connection/revoke",
            new RevokeGatewayConnectionRequest("Cambio de tesorería"), HttpStatusCode.OK);
        Assert.False(revoked.Operational); Assert.Null(revoked.Active);
        var preview = await PostAsync<PortalPaymentPreviewResponse>(s.Guardian, "/api/portal/payment-preview",
            new PortalPaymentPreviewRequest([s.LucasFutsalFee]), HttpStatusCode.OK, portal: true);
        Assert.False(preview.OnlinePaymentAvailable);
        await CheckoutAsync(s.Guardian, "connection-key-03", [s.LucasFutsalFee], HttpStatusCode.UnprocessableEntity);
        Resolve(simulator, after, GatewayPaymentState.Approved);
        Assert.Equal("Approved", (await GetAsync(s.Guardian, after.Id)).Status);
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, "/api/payments/connection/revoke", new RevokeGatewayConnectionRequest("Otra vez"), HttpStatusCode.NotFound);

        // La cuenta de hockey desvincula a TuCuota desde la pasarela: el intento falla sin cobrar y la conexión se bloquea (E6).
        await SendAsync(s.HockeyAdmin, HttpMethod.Post, "/api/dev/gateway-simulator/oauth/sellers/seller-hockey/revoke", null, HttpStatusCode.NoContent);
        var blocked = await SendAsync(s.Guardian, HttpMethod.Post, "/api/portal/checkouts", new CreatePortalCheckoutRequest([s.SofiaHockeyFee]),
            HttpStatusCode.ServiceUnavailable, portal: true, idempotencyKey: "connection-key-04");
        var blockedId = (await blocked.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(ct)).GetProperty("checkoutId").GetGuid();
        var failed = await GetAsync(s.Guardian, blockedId);
        Assert.Equal("Failed", failed.Status); Assert.Equal("gateway_connection_unauthorized", failed.StatusDetail);
        Assert.Equal("Pending", await FeeStatusAsync(s.SofiaHockeyFee, ct));
        var hockey = (await s.HockeyAdmin.GetFromJsonAsync<GatewayConnectionStatusResponse>("/api/payments/connection", ct))!;
        Assert.False(hockey.Operational); Assert.Equal("provider_authorization_rejected", hockey.History[0].EndReason);
        Assert.Contains(mailbox.Messages, x => x.Type == "payment.connection.security" && x.To == "hockey-online@example.test" && x.Body.Contains("dejó de autorizar", StringComparison.Ordinal));
        await CheckoutAsync(s.Guardian, "connection-key-05", [s.SofiaHockeyFee], HttpStatusCode.UnprocessableEntity);

        // E6: renovación automática 30 días antes del vencimiento; con la autorización retirada, la conexión se bloquea.
        _time.Advance(TimeSpan.FromMinutes(61));
        Assert.Equal("connection=linked", await LinkAsync(factory, s.FutsalAdmin, "futsal-online@example.test", "seller-futsal-3"));
        Assert.Equal(0, (await processor.RunOnceAsync(ct)).TokensRenewed);
        var renewalSql = """SELECT "TokenExpiresAt" FROM payments.connections WHERE "SellerAccountId" = 'seller-futsal-3' AND "Status" = 'Active' AND "LastRefreshedAt" IS NOT NULL""";
        _time.Advance(TimeSpan.FromDays(151));
        Assert.Equal(1, (await processor.RunOnceAsync(ct)).TokensRenewed);
        Assert.True((new DateTimeOffset((DateTime)(await ScalarAsync(renewalSql, ct))!, TimeSpan.Zero) - _time.GetUtcNow().AddDays(180)).Duration() < TimeSpan.FromMilliseconds(1));
        Assert.Equal(0, (await processor.RunOnceAsync(ct)).TokensRenewed);
        simulator.RevokeSeller("seller-futsal-3");
        _time.Advance(TimeSpan.FromDays(151));
        Assert.Equal(0, (await processor.RunOnceAsync(ct)).TokensRenewed);
        Assert.Equal("provider_authorization_revoked", await ScalarAsync(
            """SELECT "EndReason" FROM payments.connections WHERE "SellerAccountId" = 'seller-futsal-3' AND "Status" = 'Revoked'""", ct));
        Assert.Equal(0L, await ScalarAsync("""SELECT count(*) FROM payments.connections WHERE "Status" = 'Active'""", ct));

        // Las conexiones terminadas son historia inmutable.
        await Assert.ThrowsAsync<PostgresException>(async () => await ScalarAsync(
            """UPDATE payments.connections SET "Status" = 'Active', "EndedAt" = NULL WHERE "SellerAccountId" = 'seller-futsal'""", ct));
    }

    [Fact]
    [Trait("SPEC", "SPEC-018")]
    [Trait("AC", "AC-018-01;AC-018-02;AC-018-05;AC-018-06;AC-018-07;AC-018-08;AC-018-10;AC-018-12;AC-018-13;AC-018-14;AC-018-15;AC-018-16;AC-018-17")]
    public async Task ConnectionsAreMonitoredPerDisciplineAndGlobalBlocksNeedExplicitReactivation()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory();
        var simulator = factory.Services.GetRequiredService<SimulatedPaymentGateway>();
        var processor = factory.Services.GetRequiredService<TuCuota.Api.Payments.GatewayProcessor>();
        var mailbox = (TuCuota.Api.Portal.TestEmailMailbox)factory.Services.GetRequiredService<TuCuota.Api.Portal.IEmailDelivery>();
        var s = await SetUpAsync(factory, ct);
        async Task<GatewayConnectionStatusResponse> StatusAsync(HttpClient admin) =>
            (await admin.GetFromJsonAsync<GatewayConnectionStatusResponse>("/api/payments/connection", ct))!;
        int Notices(string to, string text) => mailbox.Messages.Count(x => x.Type == "payment.connection.security" && x.To == to && x.Body.Contains(text, StringComparison.Ordinal));
        // La sesión del portal vence por inactividad mientras pasa el tiempo de las verificaciones: el responsable vuelve a ingresar.
        async Task<HttpClient> GuardianAsync()
        {
            _time.Advance(TimeSpan.FromSeconds(61));
            var client = Client(factory);
            var start = await PostAsync<PortalAccessStartResponse>(client, "/api/portal/access/start", new PortalAccessStartRequest("club-online", "40111222"), HttpStatusCode.OK);
            var challenge = await PostAsync<PortalCodeResponse>(client, "/api/portal/access/code",
                new PortalCodeRequest("club-online", "40111222", start.Destinations.Single().Id), HttpStatusCode.Accepted);
            var code = mailbox.Messages.First(x => x.To == "ana@example.test" && x.Code is not null).Code!; // El buzón de prueba lista primero lo más reciente.
            await PostAsync<PortalMeResponse>(client, "/api/portal/access/verify", new PortalVerifyRequest("club-online", challenge.ChallengeId, code), HttpStatusCode.OK);
            return client;
        }
        async Task<int> CheckAsync() { _time.Advance(TimeSpan.FromMinutes(15)); return (await processor.RunOnceAsync(ct)).ConnectionsChecked; }

        // E7: cada cuenta vigente se verifica sin cobrar, como máximo una vez por intervalo (15 minutos por defecto).
        Assert.Equal(2, (await processor.RunOnceAsync(ct)).ConnectionsChecked);
        Assert.Equal(0, (await processor.RunOnceAsync(ct)).ConnectionsChecked);
        var futsal = await StatusAsync(s.FutsalAdmin);
        Assert.Equal("Operational", futsal.Active!.Health); Assert.NotNull(futsal.Active.LastCheckedAt); Assert.Null(futsal.UnavailableReason);

        // Un error aislado no desconecta (AC-018-06); tres fallas temporales consecutivas suspenden y avisan una sola vez (AC-018-01).
        simulator.Unavailable = true;
        Assert.Equal(2, await CheckAsync());
        Assert.Equal(2, await CheckAsync());
        futsal = await StatusAsync(s.FutsalAdmin);
        Assert.True(futsal.Operational); Assert.Equal(2, futsal.Active!.ConsecutiveFailures);
        Assert.Equal(2, await CheckAsync());
        Assert.Equal(2, await CheckAsync());
        futsal = await StatusAsync(s.FutsalAdmin);
        Assert.False(futsal.Operational); Assert.Equal("gateway_connection_suspended", futsal.UnavailableReason); Assert.Equal("Suspended", futsal.Active!.Health);
        Assert.Equal(1, Notices("futsal-online@example.test", "no respondió"));
        Assert.Equal(2, Notices("admin@example.test", "no respondió")); // El superadministrador recibe un aviso por disciplina afectada.
        var guardian = await GuardianAsync();
        var preview = await PostAsync<PortalPaymentPreviewResponse>(guardian, "/api/portal/payment-preview",
            new PortalPaymentPreviewRequest([s.SofiaFutsalFee]), HttpStatusCode.OK, portal: true);
        Assert.False(preview.OnlinePaymentAvailable); Assert.Contains("pausados", preview.Notice, StringComparison.Ordinal);
        Assert.Contains("gateway_connection_suspended", await (await SendAsync(guardian, HttpMethod.Post, "/api/portal/checkouts",
            new CreatePortalCheckoutRequest([s.SofiaFutsalFee]), HttpStatusCode.UnprocessableEntity, portal: true, idempotencyKey: "health-key-01"))
            .Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        // AC-018-03: la cuota sigue visible y admite pago externo.
        Assert.Equal("Pending", await FeeStatusAsync(s.SofiaFutsalFee, ct));

        // La primera verificación exitosa reactiva y avisa (AC-018-08).
        simulator.Unavailable = false;
        Assert.Equal(2, await CheckAsync());
        futsal = await StatusAsync(s.FutsalAdmin);
        Assert.True(futsal.Operational); Assert.Equal(0, futsal.Active!.ConsecutiveFailures);
        Assert.Equal(1, Notices("futsal-online@example.test", "volvió a funcionar"));

        // Una cuenta que no puede cobrar se bloquea sin afectar a las demás disciplinas (AC-018-02, AC-018-07).
        await SendAsync(s.HockeyAdmin, HttpMethod.Post, "/api/dev/gateway-simulator/oauth/sellers/seller-hockey/can-collect",
            new SimulatedSellerHealthRequest(false), HttpStatusCode.NoContent);
        Assert.Equal(2, await CheckAsync());
        var hockey = await StatusAsync(s.HockeyAdmin);
        Assert.False(hockey.Operational); Assert.Equal("Blocked", hockey.Active!.Health); Assert.Equal("seller_cannot_collect", hockey.Active.LastCheckError);
        Assert.Equal(1, Notices("hockey-online@example.test", "no puede cobrar"));
        guardian = await GuardianAsync();
        await CheckoutAsync(guardian, "health-key-02", [s.SofiaHockeyFee], HttpStatusCode.UnprocessableEntity);
        var paid = (await CheckoutAsync(guardian, "health-key-03", [s.SofiaFutsalFee], HttpStatusCode.Created))!;
        simulator.SetSellerCanCollect("seller-hockey", true);
        Assert.Equal(2, await CheckAsync());
        Assert.True((await StatusAsync(s.HockeyAdmin)).Operational);

        // Configuración global: sólo el superadministrador, dentro de los límites técnicos, con historia (AC-018-10).
        Assert.Equal(HttpStatusCode.Forbidden, (await s.FutsalAdmin.GetAsync("/api/payments/providers/current", ct)).StatusCode);
        var provider = (await s.Super.GetFromJsonAsync<GatewayProviderStatusResponse>("/api/payments/providers/current", ct))!;
        Assert.Null(provider.Current.Id); Assert.Equal(15, provider.Current.MonitorIntervalMinutes); Assert.Equal(3, provider.Current.FailureThreshold);
        await SendAsync(s.Super, HttpMethod.Put, "/api/payments/providers/current", new SetGatewayProviderSettingRequest(true, "None", 2, 3, "Muy seguido"),
            HttpStatusCode.BadRequest);
        await SendAsync(s.Super, HttpMethod.Put, "/api/payments/providers/current", new SetGatewayProviderSettingRequest(true, "Paused", 15, 3, "Modo raro"),
            HttpStatusCode.BadRequest);
        await SendAsync(s.FutsalAdmin, HttpMethod.Put, "/api/payments/providers/current", new SetGatewayProviderSettingRequest(true, "None", 30, 3, "Ajuste"),
            HttpStatusCode.Forbidden);

        // Bloqueo comercial: no se vinculan cuentas nuevas, las vigentes siguen cobrando (AC-018-12).
        _time.Advance(TimeSpan.FromSeconds(61));
        await SendAsync(s.Super, HttpMethod.Put, "/api/payments/providers/current", new SetGatewayProviderSettingRequest(true, "Commercial", 30, 3, "Fin de convenio"),
            HttpStatusCode.OK);
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, "/api/payments/connection/challenges", new { }, HttpStatusCode.Conflict);
        futsal = await StatusAsync(s.FutsalAdmin);
        Assert.True(futsal.Operational); Assert.False(futsal.LinkingAllowed); Assert.Equal("Commercial", futsal.ProviderBlock);
        Assert.Equal(2, (await processor.RunOnceAsync(ct)).ConnectionsChecked); // Un cambio de configuración rige desde la siguiente verificación.
        _time.Advance(TimeSpan.FromMinutes(15));
        Assert.Equal(0, (await processor.RunOnceAsync(ct)).ConnectionsChecked); // Ahora el intervalo es de 30 minutos.

        // Bloqueo operativo: se frenan los cobros de todas las disciplinas y la verificación exitosa no lo levanta (AC-018-13, AC-018-14).
        _time.Advance(TimeSpan.FromSeconds(1));
        await SendAsync(s.Super, HttpMethod.Put, "/api/payments/providers/current", new SetGatewayProviderSettingRequest(true, "Operational", 30, 3, "Incidente del proveedor"),
            HttpStatusCode.OK);
        Assert.Equal("gateway_provider_blocked", (await StatusAsync(s.FutsalAdmin)).UnavailableReason);
        Assert.Equal("gateway_provider_blocked", (await StatusAsync(s.HockeyAdmin)).UnavailableReason);
        guardian = await GuardianAsync();
        await CheckoutAsync(guardian, "health-key-04", [s.SofiaHockeyFee], HttpStatusCode.UnprocessableEntity);
        Assert.Equal(2, (await processor.RunOnceAsync(ct)).ConnectionsChecked);
        Assert.Equal("gateway_provider_blocked", (await StatusAsync(s.FutsalAdmin)).UnavailableReason);
        // El checkout iniciado antes del bloqueo conserva su estado y se concilia igual (AC-018-04).
        Resolve(simulator, paid, GatewayPaymentState.Approved);
        Assert.Equal("Approved", (await GetAsync(guardian, paid.Id)).Status);

        // Reactivación explícita: cada conexión se valida antes de volver a cobrar; sólo las válidas reanudan (AC-018-15, AC-018-16) y nada se cobra solo (AC-018-17).
        var checkouts = await ScalarAsync("SELECT count(*) FROM payments.checkouts", ct);
        simulator.SetSellerCanCollect("seller-hockey", false);
        _time.Advance(TimeSpan.FromSeconds(1));
        provider = (await (await SendAsync(s.Super, HttpMethod.Put, "/api/payments/providers/current",
            new SetGatewayProviderSettingRequest(true, "None", 30, 3, "Incidente resuelto"), HttpStatusCode.OK)).Content.ReadFromJsonAsync<GatewayProviderStatusResponse>(ct))!;
        Assert.NotNull(provider.Current.RevalidateSince); Assert.Equal(3, provider.History.Count);
        Assert.Equal("Incidente resuelto|Incidente del proveedor|Fin de convenio", string.Join('|', provider.History.Select(x => x.Reason)));
        Assert.Equal("gateway_connection_validating", (await StatusAsync(s.FutsalAdmin)).UnavailableReason);
        Assert.Equal(2, (await processor.RunOnceAsync(ct)).ConnectionsChecked);
        Assert.True((await StatusAsync(s.FutsalAdmin)).Operational);
        hockey = await StatusAsync(s.HockeyAdmin);
        Assert.False(hockey.Operational); Assert.Equal("gateway_connection_suspended", hockey.UnavailableReason); Assert.Equal("Blocked", hockey.Active!.Health);
        Assert.Equal(checkouts, await ScalarAsync("SELECT count(*) FROM payments.checkouts", ct));

        // La configuración es historia inmutable.
        await Assert.ThrowsAsync<PostgresException>(async () => await ScalarAsync("""UPDATE payments.provider_settings SET "GlobalBlock" = 'None'""", ct));
    }

    [Fact]
    [Trait("SPEC", "SPEC-019;SPEC-020")]
    [Trait("AC", "AC-019-08;AC-019-10;AC-019-11;AC-019-12;AC-019-13;AC-019-14;AC-019-15;AC-019-16;AC-019-17;AC-020-01;AC-020-02;AC-020-03;AC-020-05;AC-020-06;AC-020-07;AC-020-08;AC-020-09;AC-020-10;AC-020-11;AC-020-12;AC-020-13;AC-020-14")]
    public async Task UncertainPaymentsNeedExternalEvidenceAndOnlyTheSuperadministratorReleasesThem()
    {
        var ct = TestContext.Current.CancellationToken;
        // Repositorio privado compatible con S3 (E10), sólo para la prueba.
        await using var storage = new DotNet.Testcontainers.Builders.ContainerBuilder("versity/versitygw:v1.11.0")
            .WithCommand("--access", EvidenceAccessKey, "--secret", EvidenceSecretKey, "--port", ":7070", "posix", "/tmp")
            .WithPortBinding(7070, true)
            .WithWaitStrategy(DotNet.Testcontainers.Builders.Wait.ForUnixContainer().UntilInternalTcpPortIsAvailable(7070)).Build();
        await storage.StartAsync(ct);
        var storageUrl = $"http://{storage.Hostname}:{storage.GetMappedPublicPort(7070)}";
        using var s3 = new Amazon.S3.AmazonS3Client(new Amazon.Runtime.BasicAWSCredentials(EvidenceAccessKey, EvidenceSecretKey),
            new Amazon.S3.AmazonS3Config { ServiceURL = storageUrl, ForcePathStyle = true, UseHttp = true, AuthenticationRegion = "us-east-1" });
        await s3.PutBucketAsync(EvidenceBucket, ct);

        await using var factory = CreateFactory(storageUrl);
        var simulator = factory.Services.GetRequiredService<SimulatedPaymentGateway>();
        var processor = factory.Services.GetRequiredService<TuCuota.Api.Payments.GatewayProcessor>();
        var mailbox = (TuCuota.Api.Portal.TestEmailMailbox)factory.Services.GetRequiredService<TuCuota.Api.Portal.IEmailDelivery>();
        var s = await SetUpAsync(factory, ct);

        // Tres pagos inciertos: aprobado sin importe (A y C) y aprobado por un importe distinto (B). Las cuotas siguen protegidas (AC-019-10).
        async Task<OnlineCheckoutResponse> UncertainAsync(string key, Guid fee, decimal? paid, string detail)
        {
            var checkout = (await CheckoutAsync(s.Guardian, key, [fee], HttpStatusCode.Created))!;
            Assert.True(simulator.ForceResult(Reference(checkout), GatewayPaymentState.Approved, paid, detail));
            var current = await GetAsync(s.Guardian, checkout.Id);
            Assert.Equal("Uncertain", current.Status);
            return current;
        }
        var a = await UncertainAsync("uncertain-key-a", s.SofiaFutsalFee, null, "refunded");
        var b = await UncertainAsync("uncertain-key-b", s.TomasFutsalFee, 999m, "accredited");
        var c = await UncertainAsync("uncertain-key-c", s.LucasFutsalFee, null, "charged_back");
        await CheckoutAsync(s.Guardian, "uncertain-key-a2", [s.SofiaFutsalFee], HttpStatusCode.Conflict);
        Assert.Equal("Pending", await FeeStatusAsync(s.SofiaFutsalFee, ct));

        async Task<List<UncertainPaymentResponse>> CasesAsync(HttpClient client, string path = "/api/payments/uncertain") =>
            (await client.GetFromJsonAsync<List<UncertainPaymentResponse>>(path, ct))!;
        var cases = await CasesAsync(s.FutsalAdmin);
        Assert.Equal(3, cases.Count); Assert.Empty(await CasesAsync(s.HockeyAdmin));
        var caseA = cases.Single(x => x.CheckoutId == a.Id);
        Assert.NotNull(caseA.UncertainSince); Assert.Equal(48, caseA.ExternalReference.Length);

        // Evidencia: tipo aceptado, PDF/JPG/PNG por contenido real, hasta 10 MB (E9–E10).
        var pdf = Encoding.UTF8.GetBytes($"%PDF-1.4 respuesta del soporte: la operación {caseA.ExternalReference} no registra cobro");
        await UploadAsync(s.FutsalAdmin, $"/api/payments/uncertain/{a.Id}/evidence", pdf, "Declaracion", HttpStatusCode.BadRequest);
        await UploadAsync(s.FutsalAdmin, $"/api/payments/uncertain/{a.Id}/evidence", Encoding.UTF8.GetBytes("no es un pdf"), EvidenceKinds.ProviderSupportResponse,
            HttpStatusCode.BadRequest);
        var huge = new byte[EvidencePolicy.MaxBytes + 1]; "%PDF-"u8.CopyTo(huge);
        await UploadAsync(s.FutsalAdmin, $"/api/payments/uncertain/{a.Id}/evidence", huge, EvidenceKinds.ProviderSupportResponse, HttpStatusCode.BadRequest);
        var first = (await (await UploadAsync(s.FutsalAdmin, $"/api/payments/uncertain/{a.Id}/evidence", pdf, EvidenceKinds.ProviderSupportResponse,
            HttpStatusCode.Created)).Content.ReadFromJsonAsync<FinancialEvidenceResponse>(ct))!;
        Assert.Equal("application/pdf", first.ContentType); Assert.Equal(1, first.Version);
        await UploadAsync(s.HockeyAdmin, $"/api/payments/uncertain/{a.Id}/evidence", pdf, EvidenceKinds.ProviderSupportResponse, HttpStatusCode.NotFound);

        // Cifrada y aislada por club y disciplina en el repositorio (AC-020-08), y nunca sobrescribible (AC-020-09).
        var key = (string)(await ScalarAsync($"""SELECT "StorageKey" FROM payments.evidence WHERE "Id" = '{first.Id}'""", ct))!;
        Assert.StartsWith($"{caseA.ClubId:N}/{caseA.DisciplineId:N}/", key, StringComparison.Ordinal);
        using (var stored = await s3.GetObjectAsync(EvidenceBucket, key, ct))
        using (var buffer = new MemoryStream())
        {
            await stored.ResponseStream.CopyToAsync(buffer, ct);
            Assert.DoesNotContain("respuesta del soporte", Encoding.UTF8.GetString(buffer.ToArray()), StringComparison.Ordinal);
        }
        await Assert.ThrowsAsync<TuCuota.Api.Payments.Evidence.EvidenceObjectExistsException>(() =>
            factory.Services.GetRequiredService<TuCuota.Api.Payments.Evidence.IEvidenceStore>().PutAsync(key, [1, 2, 3], ct));
        await Assert.ThrowsAsync<PostgresException>(async () => await ScalarAsync($"""UPDATE payments.evidence SET "Sha256" = 'x' WHERE "Id" = '{first.Id}'""", ct));

        // Acceso temporal de 5 minutos, sólo para quien lo pidió y dentro de su ámbito; todo auditado (AC-020-05/06/07).
        var access = (await (await SendAsync(s.FutsalAdmin, HttpMethod.Post, $"/api/payments/uncertain/evidence/{first.Id}/access", null, HttpStatusCode.OK))
            .Content.ReadFromJsonAsync<EvidenceAccessResponse>(ct))!;
        var download = await s.FutsalAdmin.GetAsync(access.DownloadUrl, ct);
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(pdf, await download.Content.ReadAsByteArrayAsync(ct));
        Assert.Equal("no-store", download.Headers.CacheControl!.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await s.HockeyAdmin.GetAsync(access.DownloadUrl, ct)).StatusCode);
        await SendAsync(s.HockeyAdmin, HttpMethod.Post, $"/api/payments/uncertain/evidence/{first.Id}/access", null, HttpStatusCode.NotFound);
        Assert.NotEqual(HttpStatusCode.OK, (await Client(factory).GetAsync(access.DownloadUrl, ct)).StatusCode); // Un enlace no reemplaza la sesión.
        _time.Advance(TimeSpan.FromMinutes(6));
        Assert.Equal(HttpStatusCode.Gone, (await s.FutsalAdmin.GetAsync(access.DownloadUrl, ct)).StatusCode);
        Assert.Equal(1L, await ScalarAsync($"""SELECT count(*) FROM payments.audit_events WHERE "Action" = 'payment.evidence.downloaded' AND "ResourceId" = '{first.Id}'""", ct));
        Assert.Equal(3L, await ScalarAsync($"""SELECT count(*) FROM payments.audit_events WHERE "Action" = 'payment.evidence.access_denied' AND "ResourceId" = '{first.Id}'""", ct));

        // Versión corregida con motivo; la anterior queda reemplazada pero consultable (AC-020-10/11/12).
        var corrected = Encoding.UTF8.GetBytes($"%PDF-1.4 respuesta corregida del soporte para {caseA.ExternalReference}");
        await UploadAsync(s.FutsalAdmin, $"/api/payments/uncertain/{a.Id}/evidence", corrected, EvidenceKinds.ProviderSupportResponse, HttpStatusCode.BadRequest,
            replaces: first.Id);
        var second = (await (await UploadAsync(s.FutsalAdmin, $"/api/payments/uncertain/{a.Id}/evidence", corrected, EvidenceKinds.ProviderSupportResponse,
            HttpStatusCode.Created, replaces: first.Id, reason: "El soporte envió la respuesta completa")).Content.ReadFromJsonAsync<FinancialEvidenceResponse>(ct))!;
        Assert.Equal(2, second.Version); Assert.Equal(first.Id, second.PreviousVersionId); Assert.Equal(first.Id, second.RootId);
        await UploadAsync(s.FutsalAdmin, $"/api/payments/uncertain/{a.Id}/evidence", corrected, EvidenceKinds.ProviderSupportResponse, HttpStatusCode.Conflict,
            replaces: first.Id, reason: "Otra corrección");
        caseA = (await CasesAsync(s.FutsalAdmin)).Single(x => x.CheckoutId == a.Id);
        Assert.Equal(2, caseA.Evidence.Count); Assert.NotNull(caseA.Evidence.Single(x => x.Id == first.Id).ReplacedAt);
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, $"/api/payments/uncertain/evidence/{first.Id}/access", null, HttpStatusCode.OK);

        // La declaración del administrador no basta: no puede resolver (AC-019-12).
        var resolveA = $"/api/admin/uncertain-payments/{caseA.ClubId}/{caseA.DisciplineId}/{a.Id}/resolve";
        const string Justification = "El soporte de la pasarela confirma por escrito que la operación no registró cobro.";
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, resolveA, new ResolveUncertainPaymentRequest(Justification, caseA.ExternalReference, [second.Id]),
            HttpStatusCode.Forbidden);
        // Justificación y evidencia vigente obligatorias; la referencia debe identificar la operación (AC-019-14).
        await SendAsync(s.Super, HttpMethod.Post, resolveA, new ResolveUncertainPaymentRequest(Justification, caseA.ExternalReference, []), HttpStatusCode.BadRequest);
        await SendAsync(s.Super, HttpMethod.Post, resolveA, new ResolveUncertainPaymentRequest("corto", caseA.ExternalReference, [second.Id]), HttpStatusCode.BadRequest);
        await SendAsync(s.Super, HttpMethod.Post, resolveA, new ResolveUncertainPaymentRequest(Justification, "otra-operacion", [second.Id]), HttpStatusCode.BadRequest);
        await SendAsync(s.Super, HttpMethod.Post, resolveA, new ResolveUncertainPaymentRequest(Justification, caseA.ExternalReference, [first.Id]), HttpStatusCode.BadRequest);

        // Con confirmación oficial de cobro nunca se resuelve como impago (AC-019-15).
        var caseB = (await CasesAsync(s.Super, "/api/admin/uncertain-payments")).Single(x => x.CheckoutId == b.Id);
        var evidenceB = (await (await UploadAsync(s.Super, $"/api/admin/uncertain-payments/{caseB.ClubId}/{caseB.DisciplineId}/{b.Id}/evidence",
            Encoding.UTF8.GetBytes("%PDF-1.4 reporte"), EvidenceKinds.AccountActivityReport, HttpStatusCode.Created)).Content.ReadFromJsonAsync<FinancialEvidenceResponse>(ct))!;
        Assert.Contains("official_payment_confirmed", await (await SendAsync(s.Super, HttpMethod.Post,
            $"/api/admin/uncertain-payments/{caseB.ClubId}/{caseB.DisciplineId}/{b.Id}/resolve",
            new ResolveUncertainPaymentRequest(Justification, caseB.ProviderReference, [evidenceB.Id]), HttpStatusCode.Conflict)).Content.ReadAsStringAsync(ct),
            StringComparison.Ordinal);

        // Resolución válida: libera las cuotas, conserva el intento y audita todo (AC-019-13, AC-019-17).
        var resolved = (await (await SendAsync(s.Super, HttpMethod.Post, resolveA, new ResolveUncertainPaymentRequest(Justification, caseA.ExternalReference,
            [second.Id]), HttpStatusCode.OK)).Content.ReadFromJsonAsync<UncertainPaymentResponse>(ct))!;
        Assert.Equal("Released", resolved.Status); Assert.Equal([second.Id], resolved.Resolution!.EvidenceIds); Assert.Equal([s.SofiaFutsalFee], resolved.Resolution.FeeIds);
        Assert.Equal("Released", (await GetAsync(s.Guardian, a.Id)).Status);
        Assert.Contains(mailbox.Messages, x => x.Type == "payment.uncertain.released" && x.To == "futsal-online@example.test");
        Assert.Equal(1L, await ScalarAsync($"""SELECT count(*) FROM payments.audit_events WHERE "Action" = 'payment.checkout.released' AND "ResourceId" = '{a.Id}'""", ct));
        await SendAsync(s.Super, HttpMethod.Post, resolveA, new ResolveUncertainPaymentRequest(Justification, caseA.ExternalReference, [second.Id]), HttpStatusCode.Conflict);
        var retry = (await CheckoutAsync(s.Guardian, "uncertain-key-a3", [s.SofiaFutsalFee], HttpStatusCode.Created))!;
        Assert.NotEqual(a.Id, retry.Id);

        // Corregir la evidencia usada no cambia la resolución: la señala para revisión (AC-020-13/14).
        await UploadAsync(s.FutsalAdmin, $"/api/payments/uncertain/{a.Id}/evidence", Encoding.UTF8.GetBytes("%PDF-1.4 el soporte rectifica"),
            EvidenceKinds.ProviderSupportResponse, HttpStatusCode.Created, replaces: second.Id, reason: "El soporte rectificó su respuesta");
        caseA = (await CasesAsync(s.FutsalAdmin)).Single(x => x.CheckoutId == a.Id);
        Assert.Equal("Released", caseA.Status); Assert.StartsWith("evidence_corrected:", caseA.Resolution!.FlagReason, StringComparison.Ordinal);
        Assert.Contains(mailbox.Messages, x => x.Type == "payment.uncertain.review" && x.To == "admin@example.test");

        // Un cobro oficial tardío crea una discrepancia sin imputar (AC-019-16).
        var referenceA = (string)(await ScalarAsync($"""SELECT "ProviderReference" FROM payments.checkouts WHERE "Id" = '{a.Id}'""", ct))!;
        Assert.True(simulator.ForceResult(referenceA, GatewayPaymentState.Approved, a.Total, "accredited"));
        Assert.Equal("Released", (await GetAsync(s.Guardian, a.Id)).Status);
        Assert.Equal("Released", (await GetAsync(s.Guardian, a.Id)).Status);
        caseA = (await CasesAsync(s.FutsalAdmin)).Single(x => x.CheckoutId == a.Id);
        Assert.Equal("ApprovedAfterRelease", Assert.Single(caseA.Discrepancies).Kind);
        Assert.Equal("Pending", await FeeStatusAsync(s.SofiaFutsalFee, ct));
        Assert.Equal(0L, await ScalarAsync($"""SELECT count(*) FROM payments.allocations WHERE "FeeId" = '{s.SofiaFutsalFee}'""", ct));

        // C se resuelve con un reporte de actividad cargado por el superadministrador.
        var caseC = (await CasesAsync(s.Super, "/api/admin/uncertain-payments")).Single(x => x.CheckoutId == c.Id);
        var evidenceC = (await (await UploadAsync(s.Super, $"/api/admin/uncertain-payments/{caseC.ClubId}/{caseC.DisciplineId}/{c.Id}/evidence",
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3], EvidenceKinds.AccountActivityReport, HttpStatusCode.Created))
            .Content.ReadFromJsonAsync<FinancialEvidenceResponse>(ct))!;
        Assert.Equal("image/png", evidenceC.ContentType);
        var superAccess = (await (await SendAsync(s.Super, HttpMethod.Post,
            $"/api/admin/uncertain-payments/{caseC.ClubId}/{caseC.DisciplineId}/evidence/{evidenceC.Id}/access", null, HttpStatusCode.OK))
            .Content.ReadFromJsonAsync<EvidenceAccessResponse>(ct))!;
        Assert.Equal(HttpStatusCode.OK, (await s.Super.GetAsync(superAccess.DownloadUrl, ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await s.FutsalAdmin.GetAsync(superAccess.DownloadUrl, ct)).StatusCode);
        await SendAsync(s.Super, HttpMethod.Post, $"/api/admin/uncertain-payments/{caseC.ClubId}/{caseC.DisciplineId}/{c.Id}/resolve",
            new ResolveUncertainPaymentRequest(Justification, caseC.ProviderReference, [evidenceC.Id]), HttpStatusCode.OK);

        // Retención global configurable por el superadministrador, con mínimo legal e historia (AC-020-01).
        await SendAsync(s.Super, HttpMethod.Put, "/api/payments/evidence-retention", new SetEvidenceRetentionRequest(5, "Muy corto"), HttpStatusCode.BadRequest);
        await SendAsync(s.FutsalAdmin, HttpMethod.Put, "/api/payments/evidence-retention", new SetEvidenceRetentionRequest(12, "Ajuste"), HttpStatusCode.Forbidden);
        var retention = (await (await SendAsync(s.Super, HttpMethod.Put, "/api/payments/evidence-retention", new SetEvidenceRetentionRequest(12, "Recomendación legal"),
            HttpStatusCode.OK)).Content.ReadFromJsonAsync<EvidenceRetentionStatusResponse>(ct))!;
        Assert.Equal(12, retention.Current.Years); Assert.Single(retention.History);

        // E8: a las 48 h se avisa una sola vez del incierto B, sin cambiar su estado ni liberar cuotas (AC-019-11).
        Assert.Equal(0, (await processor.RunOnceAsync(ct)).UncertainAlerted);
        _time.Advance(TimeSpan.FromHours(49));
        Assert.Equal(1, (await processor.RunOnceAsync(ct)).UncertainAlerted);
        Assert.Equal(0, (await processor.RunOnceAsync(ct)).UncertainAlerted);
        Assert.Contains(mailbox.Messages, x => x.Type == "payment.uncertain.overdue" && x.To == "futsal-online@example.test");
        Assert.Equal("Uncertain", await CheckoutStatusAsync(b.Id, ct));
        Assert.True((bool)(await ScalarAsync($"""SELECT "HoldActive" FROM payments.checkout_items WHERE "CheckoutId" = '{b.Id}'""", ct))!);

        // Vencida la retención, sólo se elimina el archivo sin causa de preservación; la historia queda (AC-020-02/03).
        _time.Advance(TimeSpan.FromDays(366 * 12));
        Assert.Equal(1, (await processor.RunOnceAsync(ct)).EvidenceFilesDeleted);
        Assert.NotNull(await ScalarAsync($"""SELECT "FileDeletedAt" FROM payments.evidence WHERE "Id" = '{evidenceC.Id}'""", ct));
        Assert.Equal(4L, await ScalarAsync("""SELECT count(*) FROM payments.evidence WHERE "FileDeletedAt" IS NULL""", ct));
        Assert.Equal(1L, await ScalarAsync($"""SELECT count(*) FROM payments.uncertain_resolutions WHERE "CheckoutId" = '{c.Id}'""", ct));
        Assert.Equal(1L, await ScalarAsync($"""SELECT count(*) FROM payments.audit_events WHERE "Action" = 'payment.evidence.file_deleted' AND "ResourceId" = '{evidenceC.Id}'""", ct));
        var keyC = (string)(await ScalarAsync($"""SELECT "StorageKey" FROM payments.evidence WHERE "Id" = '{evidenceC.Id}'""", ct))!;
        await Assert.ThrowsAsync<Amazon.S3.AmazonS3Exception>(() => s3.GetObjectMetadataAsync(EvidenceBucket, keyC, ct));
        Assert.Equal(0, (await processor.RunOnceAsync(ct)).EvidenceFilesDeleted);
        await Assert.ThrowsAsync<PostgresException>(async () => await ScalarAsync($"""DELETE FROM payments.uncertain_resolutions WHERE "CheckoutId" = '{c.Id}'""", ct));
    }

    [Fact]
    [Trait("SPEC", "SPEC-008;SPEC-009;SPEC-010;SPEC-014")]
    [Trait("AC", "AC-009-01;AC-009-02;AC-009-03;AC-009-04;AC-009-05;AC-009-06;AC-009-07;AC-009-09;AC-009-10;AC-009-11;AC-009-12;AC-009-13;AC-010-01;AC-010-02;AC-010-03;AC-010-04;AC-010-05;AC-010-06;AC-010-07;AC-010-08;AC-010-10;AC-010-11;AC-010-12;AC-010-13;AC-010-14;AC-014-06;AC-014-07;AC-014-10;AC-014-11")]
    public async Task ReconciliationComparesSettlementsWithoutTouchingPaymentsAndAlertsOncePerIncident()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var factory = CreateFactory();
        var simulator = factory.Services.GetRequiredService<SimulatedPaymentGateway>();
        var processor = factory.Services.GetRequiredService<TuCuota.Api.Payments.GatewayProcessor>();
        var mailbox = (TuCuota.Api.Portal.TestEmailMailbox)factory.Services.GetRequiredService<TuCuota.Api.Portal.IEmailDelivery>();
        var s = await SetUpAsync(factory, ct);

        async Task<OnlineCheckoutResponse> ApproveAsync(string key, Guid fee)
        {
            var created = (await CheckoutAsync(s.Guardian, key, [fee], HttpStatusCode.Created))!;
            Resolve(simulator, created, GatewayPaymentState.Approved);
            var approved = await GetAsync(s.Guardian, created.Id);
            Assert.Equal("Approved", approved.Status);
            return created;
        }
        var a = await ApproveAsync("recon-key-a", s.SofiaFutsalFee);
        var b = await ApproveAsync("recon-key-b", s.TomasFutsalFee);
        var c = await ApproveAsync("recon-key-c", s.LucasFutsalFee);
        var h = await ApproveAsync("recon-key-h", s.SofiaHockeyFee);
        // B: la pasarela liquidó un cargo de servicio distinto; C: la pasarela no informa el cobro.
        simulator.ForceSettlement(Reference(b), new GatewaySettlement(GatewaySettlementState.Released, "simpay-b", 10500m, 430.50m, 400m, 9669.50m,
            _time.GetUtcNow(), "released"));
        simulator.ForceSettlement(Reference(c), new GatewaySettlement(GatewaySettlementState.NotFound, null, null, null, null, null, null, "not_found"));

        // AC-009-01: sin conciliar, el pago sigue aprobado y no hay liquidación registrada.
        Assert.Empty((await s.FutsalAdmin.GetFromJsonAsync<List<OnlineSettlementResponse>>("/api/reconciliation/settlements", ct))!);

        // AC-010-12 / AC-010-02: el delegado consulta pero no ejecuta ni configura; el administrador no cambia la configuración global.
        await SendAsync(s.Delegate, HttpMethod.Post, "/api/reconciliation/runs", new StartReconciliationRunRequest("AllPending"), HttpStatusCode.Forbidden);
        await SendAsync(s.FutsalAdmin, HttpMethod.Put, "/api/admin/reconciliation/settings", new SetReconciliationSettingRequest(24, 5, "intento"), HttpStatusCode.Forbidden);
        // AC-010-10 / AC-010-11: el administrador no incluye otra disciplina ni operaciones ajenas.
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, "/api/reconciliation/runs", new StartReconciliationRunRequest("Operation", Operation: h.Id.ToString()),
            HttpStatusCode.NotFound);
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, "/api/reconciliation/runs", new StartReconciliationRunRequest("DateRange", new DateOnly(2027, 1, 10),
            new DateOnly(2027, 1, 1)), HttpStatusCode.BadRequest);

        // AC-009-02/03: ejecución manual de todas las pendientes de la disciplina.
        var first = Assert.Single(await RunAsync(s.FutsalAdmin, new StartReconciliationRunRequest("AllPending")));
        Assert.Equal("Succeeded", first.Result); Assert.Equal("Manual", first.Trigger);
        Assert.Equal(3, first.Processed); Assert.Equal(1, first.Pending); Assert.Equal(1, first.Settled); Assert.Equal(1, first.Missing);
        Assert.Equal(2, first.DifferencesCreated);
        var settlements = (await s.FutsalAdmin.GetFromJsonAsync<List<OnlineSettlementResponse>>("/api/reconciliation/settlements", ct))!;
        var settledA = settlements.Single(x => x.CheckoutId == a.Id);
        Assert.Equal("Pending", settledA.Status); Assert.Equal(10500m, settledA.SettledGross); Assert.Equal(430.50m, settledA.GatewayFee);
        Assert.Equal(500m, settledA.PlatformFee); Assert.Equal(9569.50m, settledA.NetAmount); Assert.Equal("seller-futsal", settledA.Recipient);
        Assert.Equal("Approved", await CheckoutStatusAsync(a.Id, ct));
        var differences = (await s.FutsalAdmin.GetFromJsonAsync<List<ReconciliationDifferenceResponse>>("/api/reconciliation/differences", ct))!;
        var amount = Assert.Single(differences, x => x.Kind == "AmountMismatch");
        Assert.Equal(b.Id, amount.CheckoutId); Assert.Equal(500m, amount.ExpectedAmount); Assert.Equal(400m, amount.SettledAmount);
        Assert.Equal(-100m, amount.DifferenceAmount); Assert.Equal("simpay-b", amount.OperationReference); Assert.Equal("seller-futsal", amount.Recipient);
        var missing = Assert.Single(differences, x => x.Kind == "MissingOperation");
        Assert.Equal(c.Id, missing.CheckoutId); Assert.Equal("Detected", missing.Status);
        var futsalId = missing.DisciplineId;
        // AC-009-05 / AC-009-10: cada administrador ve sólo su disciplina; el delegado ve todo su club en modo lectura.
        Assert.Empty((await s.HockeyAdmin.GetFromJsonAsync<List<ReconciliationDifferenceResponse>>("/api/reconciliation/differences", ct))!);
        Assert.Equal(2, (await s.Delegate.GetFromJsonAsync<List<ReconciliationDifferenceResponse>>("/api/reconciliation/differences", ct))!.Count);
        await SendAsync(s.Delegate, HttpMethod.Post, $"/api/reconciliation/differences/{missing.Id}/review", null, HttpStatusCode.Forbidden);

        // AC-010-14: reconsultar no duplica: B ya liquidada no se vuelve a consultar y C actualiza su diferencia.
        var second = Assert.Single(await RunAsync(s.FutsalAdmin, new StartReconciliationRunRequest("AllPending")));
        Assert.Equal(2, second.Processed); Assert.Equal(0, second.DifferencesCreated); Assert.Equal(1, second.DifferencesUpdated);
        Assert.Equal(2L, await ScalarAsync("""SELECT count(*) FROM reconciliation.differences""", ct));
        var byOperation = Assert.Single(await RunAsync(s.FutsalAdmin, new StartReconciliationRunRequest("Operation", Operation: b.Id.ToString())));
        Assert.Equal(1, byOperation.Processed); Assert.Equal(0, byOperation.DifferencesCreated);

        // AC-010-08: con otra ejecución en curso sobre la disciplina, la manual se rechaza sin registros.
        await using (var holder = new NpgsqlConnection(_postgres.GetConnectionString()))
        {
            await holder.OpenAsync(ct);
            await using (var take = new NpgsqlCommand($"SELECT pg_advisory_lock(hashtextextended('reconciliation:{futsalId}', 0))", holder))
                await take.ExecuteScalarAsync(ct);
            await SendAsync(s.FutsalAdmin, HttpMethod.Post, "/api/reconciliation/runs", new StartReconciliationRunRequest("AllPending"), HttpStatusCode.Conflict);
        }

        // AC-010-07: pasarela caída: error registrado, sin alterar estados, incidente interno sin correo; la recuperación lo resuelve.
        var mails = mailbox.Messages.Count;
        simulator.Unavailable = true;
        var down = Assert.Single(await RunAsync(s.FutsalAdmin, new StartReconciliationRunRequest("AllPending")));
        Assert.Equal("Failed", down.Result); Assert.Equal(2, down.Errors); Assert.NotNull(down.ErrorSummary);
        Assert.Equal("Pending", (await s.FutsalAdmin.GetFromJsonAsync<List<OnlineSettlementResponse>>("/api/reconciliation/settlements", ct))!
            .Single(x => x.CheckoutId == a.Id).Status);
        var failedNotice = Assert.Single((await s.FutsalAdmin.GetFromJsonAsync<List<InternalNotificationResponse>>("/api/notifications/internal?activeOnly=true", ct))!,
            x => x.Type == "reconciliation.run.failed");
        Assert.Null(failedNotice.ReadAt);
        Assert.Single(await RunAsync(s.FutsalAdmin, new StartReconciliationRunRequest("AllPending")), x => x.Result == "Failed");
        var again = (await s.FutsalAdmin.GetFromJsonAsync<List<InternalNotificationResponse>>("/api/notifications/internal", ct))!;
        Assert.Equal(2, Assert.Single(again, x => x.Type == "reconciliation.run.failed").Occurrences);
        simulator.Unavailable = false;
        Assert.Equal("Succeeded", Assert.Single(await RunAsync(s.FutsalAdmin, new StartReconciliationRunRequest("AllPending"))).Result);
        var resolvedNotice = Assert.Single((await s.FutsalAdmin.GetFromJsonAsync<List<InternalNotificationResponse>>("/api/notifications/internal", ct))!,
            x => x.Type == "reconciliation.run.failed");
        Assert.NotNull(resolvedNotice.ResolvedAt); Assert.Null(resolvedNotice.ReadAt); Assert.Equal("Automatic", resolvedNotice.ResolutionSource);
        Assert.DoesNotContain((await s.FutsalAdmin.GetFromJsonAsync<List<InternalNotificationResponse>>("/api/notifications/internal?activeOnly=true", ct))!,
            x => x.Type == "reconciliation.run.failed");
        Assert.Equal(mails, mailbox.Messages.Count);

        // Liquidación demorada: superada la fecha de liberación, la diferencia se detecta; al liberarse queda despejada pero no se resuelve sola.
        simulator.ForceSettlement(Reference(a), new GatewaySettlement(GatewaySettlementState.Pending, "simpay-a", 10500m, 430.50m, 500m, 9569.50m,
            _time.GetUtcNow().AddHours(-1), "pending"));
        Assert.Equal(1, Assert.Single(await RunAsync(s.FutsalAdmin, new StartReconciliationRunRequest("AllPending"))).DifferencesCreated);
        simulator.ForceSettlement(Reference(a), new GatewaySettlement(GatewaySettlementState.Released, "simpay-a", 10500m, 430.50m, 500m, 9569.50m,
            _time.GetUtcNow(), "released"));
        Assert.Equal(1, Assert.Single(await RunAsync(s.FutsalAdmin, new StartReconciliationRunRequest("AllPending"))).Settled);
        var late = Assert.Single((await s.FutsalAdmin.GetFromJsonAsync<List<ReconciliationDifferenceResponse>>("/api/reconciliation/differences", ct))!,
            x => x.Kind == "PendingSettlement");
        Assert.NotNull(late.ClearedAt); Assert.Equal("Detected", late.Status);

        // E11 y catálogo: tipo activo y motivo obligatorios; la resolución conserva el tipo usado (AC-009-06/07/11/12/13).
        var types = (await s.FutsalAdmin.GetFromJsonAsync<List<ResolutionTypeResponse>>("/api/reconciliation/resolution-types", ct))!;
        var gatewayCost = types.Single(x => x.Name == "Costo de pasarela distinto al previsto");
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, $"/api/reconciliation/differences/{amount.Id}/resolve",
            new ResolveDifferenceRequest(gatewayCost.Id, "Sin revisión previa"), HttpStatusCode.Conflict);
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, $"/api/reconciliation/differences/{amount.Id}/review", null, HttpStatusCode.OK);
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, $"/api/reconciliation/differences/{amount.Id}/resolve", new ResolveDifferenceRequest(null, "Falta tipo"),
            HttpStatusCode.BadRequest);
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, $"/api/reconciliation/differences/{amount.Id}/resolve", new ResolveDifferenceRequest(gatewayCost.Id, " "),
            HttpStatusCode.BadRequest);
        var custom = await PostAsync<ResolutionTypeResponse>(s.Super, "/api/admin/reconciliation/resolution-types",
            new SaveResolutionTypeRequest("Ajuste acordado con el club", "Acuerdo comercial puntual."));
        await SendAsync(s.Super, HttpMethod.Put, $"/api/admin/reconciliation/resolution-types/{custom.Id}",
            new SaveResolutionTypeRequest("Ajuste acordado con el club", "Acuerdo comercial puntual.", false), HttpStatusCode.OK);
        Assert.DoesNotContain((await s.FutsalAdmin.GetFromJsonAsync<List<ResolutionTypeResponse>>("/api/reconciliation/resolution-types", ct))!, x => x.Id == custom.Id);
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, $"/api/reconciliation/differences/{amount.Id}/resolve", new ResolveDifferenceRequest(custom.Id, "Tipo inactivo"),
            HttpStatusCode.BadRequest);
        var resolved = (await (await SendAsync(s.FutsalAdmin, HttpMethod.Post, $"/api/reconciliation/differences/{amount.Id}/resolve",
            new ResolveDifferenceRequest(gatewayCost.Id, "Mercado Pago aplicó la tarifa vigente al cargo de servicio."), HttpStatusCode.OK))
            .Content.ReadFromJsonAsync<ReconciliationDifferenceResponse>(ct))!;
        Assert.Equal("Resolved", resolved.Status); Assert.Equal(gatewayCost.Name, resolved.ResolutionTypeName); Assert.NotNull(resolved.ResolvedBy);
        await SendAsync(s.Super, HttpMethod.Put, $"/api/admin/reconciliation/resolution-types/{gatewayCost.Id}",
            new SaveResolutionTypeRequest("Costo de pasarela", "Descripción nueva.", true), HttpStatusCode.OK);
        Assert.Equal("Costo de pasarela distinto al previsto", (await s.FutsalAdmin.GetFromJsonAsync<List<ReconciliationDifferenceResponse>>(
            "/api/reconciliation/differences", ct))!.Single(x => x.Id == amount.Id).ResolutionTypeName);
        var changes = (await s.Super.GetFromJsonAsync<List<ResolutionTypeChangeResponse>>("/api/admin/reconciliation/resolution-types/changes", ct))!;
        Assert.Contains(changes, x => x.ResolutionTypeId == gatewayCost.Id && x.Before!.Contains("distinto al previsto", StringComparison.Ordinal));
        Assert.Equal(2, changes.Count(x => x.ResolutionTypeId == custom.Id));
        // AC-009-09: el pago original no cambia y la resolución no se reescribe en la base.
        Assert.Equal("Approved", await CheckoutStatusAsync(b.Id, ct));
        await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync($"""UPDATE reconciliation.differences SET "ResolutionReason" = 'otro' WHERE "Id" = '{amount.Id}' RETURNING 1""", ct));
        await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync($"""DELETE FROM reconciliation.differences WHERE "Id" = '{missing.Id}' RETURNING 1""", ct));

        // E11: sólo el superadministrador reabre, con motivo, creando un registro nuevo.
        var clubId = (Guid)(await ScalarAsync($"""SELECT "ClubId" FROM payments.checkouts WHERE "Id" = '{b.Id}'""", ct))!;
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, $"/api/admin/reconciliation/{clubId}/differences/{amount.Id}/reopen",
            new ReopenDifferenceRequest("Reapertura no autorizada"), HttpStatusCode.Forbidden);
        await SendAsync(s.Super, HttpMethod.Post, $"/api/admin/reconciliation/{clubId}/differences/{amount.Id}/reopen", new ReopenDifferenceRequest("corto"),
            HttpStatusCode.BadRequest);
        var reopened = await PostAsync<ReconciliationDifferenceResponse>(s.Super, $"/api/admin/reconciliation/{clubId}/differences/{amount.Id}/reopen",
            new ReopenDifferenceRequest("El soporte informó un error en la tarifa aplicada."));
        Assert.Equal("Detected", reopened.Status); Assert.Equal(amount.Id, reopened.ReopenedFromId);
        await SendAsync(s.Super, HttpMethod.Post, $"/api/admin/reconciliation/{clubId}/differences/{amount.Id}/reopen",
            new ReopenDifferenceRequest("Segundo intento de reapertura"), HttpStatusCode.Conflict);
        var all = (await s.Super.GetFromJsonAsync<List<ReconciliationDifferenceResponse>>($"/api/admin/reconciliation/{clubId}/differences", ct))!;
        Assert.Equal(reopened.Id, all.Single(x => x.Id == amount.Id).ReopenedById); Assert.Equal("Resolved", all.Single(x => x.Id == amount.Id).Status);

        // E12: plazo global auditado; alerta interna única por incidente y destinatario a los 3 días calendario (AC-010-01/03/04).
        await SendAsync(s.Super, HttpMethod.Put, "/api/admin/reconciliation/settings", new SetReconciliationSettingRequest(8, 3, "intervalo inválido"),
            HttpStatusCode.BadRequest);
        await SendAsync(s.Super, HttpMethod.Put, "/api/admin/reconciliation/settings", new SetReconciliationSettingRequest(24, 5, "Plazo provisorio"), HttpStatusCode.OK);
        Assert.Equal(2, (await processor.RunOnceAsync(ct)).ReconciledDisciplines);
        var automatic = (await s.Super.GetFromJsonAsync<List<ReconciliationRunResponse>>($"/api/admin/reconciliation/{clubId}/runs", ct))!
            .Where(x => x.Trigger == "Automatic").ToList();
        Assert.Equal(2, automatic.Count); Assert.Single(automatic.Select(x => x.ScheduledFor).Distinct());
        Assert.Equal(0, (await processor.RunOnceAsync(ct)).ReconciledDisciplines);
        Assert.DoesNotContain((await s.FutsalAdmin.GetFromJsonAsync<List<InternalNotificationResponse>>("/api/notifications/internal", ct))!,
            x => x.Type == "reconciliation.difference.overdue");
        _time.Advance(TimeSpan.FromSeconds(1));
        var settings = (await (await SendAsync(s.Super, HttpMethod.Put, "/api/admin/reconciliation/settings", new SetReconciliationSettingRequest(24, 3,
            "Valores aprobados en E12"), HttpStatusCode.OK)).Content.ReadFromJsonAsync<ReconciliationSettingsStatusResponse>(ct))!;
        Assert.Equal(3, settings.Current.AlertDays); Assert.Equal(2, settings.History.Count); Assert.Equal(5, settings.History[1].AlertDays);
        // El procesador evalúa días después (las sesiones administrativas de la prueba vencen con el reloj, así que se vuelve a hoy para consultar).
        _time.Advance(TimeSpan.FromDays(4));
        Assert.Equal(3, (await processor.RunOnceAsync(ct)).DifferencesAlerted);
        Assert.Equal(0, (await processor.RunOnceAsync(ct)).DifferencesAlerted);
        _time.Advance(TimeSpan.FromDays(-4));
        var overdue = Assert.Single((await s.FutsalAdmin.GetFromJsonAsync<List<InternalNotificationResponse>>("/api/notifications/internal?activeOnly=true", ct))!,
            x => x.Type == "reconciliation.difference.overdue");
        Assert.Single((await s.Super.GetFromJsonAsync<List<InternalNotificationResponse>>("/api/notifications/internal?activeOnly=true", ct))!,
            x => x.Type == "reconciliation.difference.overdue");
        Assert.Empty((await s.HockeyAdmin.GetFromJsonAsync<List<InternalNotificationResponse>>("/api/notifications/internal", ct))!);
        // Sin correo (AC-010-03): lo único enviado por el procesador son los avisos de pago aprobado al responsable (R6.2).
        Assert.All(mailbox.Messages.Take(mailbox.Messages.Count - mails), x => Assert.Equal("payment.online.approved", x.Type));
        await SendAsync(s.FutsalAdmin, HttpMethod.Post, $"/api/notifications/internal/{overdue.Id}/read", null, HttpStatusCode.NoContent);

        // AC-010-05: resueltas todas las diferencias vencidas, la alerta sale de la vista activa y queda en el historial.
        foreach (var pending in (await s.FutsalAdmin.GetFromJsonAsync<List<ReconciliationDifferenceResponse>>("/api/reconciliation/differences", ct))!
            .Where(x => x.Status != "Resolved"))
        {
            await SendAsync(s.FutsalAdmin, HttpMethod.Post, $"/api/reconciliation/differences/{pending.Id}/review", null, HttpStatusCode.OK);
            await SendAsync(s.FutsalAdmin, HttpMethod.Post, $"/api/reconciliation/differences/{pending.Id}/resolve",
                new ResolveDifferenceRequest(types.Single(x => x.Name == "Otro").Id, "Revisado con el soporte de la pasarela."), HttpStatusCode.OK);
        }
        Assert.DoesNotContain((await s.FutsalAdmin.GetFromJsonAsync<List<InternalNotificationResponse>>("/api/notifications/internal?activeOnly=true", ct))!,
            x => x.Type == "reconciliation.difference.overdue");
        var history = Assert.Single((await s.FutsalAdmin.GetFromJsonAsync<List<InternalNotificationResponse>>("/api/notifications/internal", ct))!,
            x => x.Type == "reconciliation.difference.overdue");
        Assert.NotNull(history.ResolvedAt); Assert.NotNull(history.ReadAt);

        // AC-009-04 / AC-008: el tablero separa aprobado de liquidado, con comisión y costo de pasarela informados.
        var dashboard = (await s.FutsalAdmin.GetFromJsonAsync<FinancialDashboardResponse>("/api/reporting/dashboard", ct))!.Totals;
        var futsalSettlements = (await s.FutsalAdmin.GetFromJsonAsync<List<OnlineSettlementResponse>>("/api/reconciliation/settlements", ct))!;
        Assert.Equal(31500m, dashboard.OnlineApproved); Assert.Equal(1500m, dashboard.PlatformCommission);
        Assert.Equal(futsalSettlements.Sum(x => x.GatewayFee ?? 0m), dashboard.GatewayCost);
        Assert.Equal(futsalSettlements.Where(x => x.Status == "Settled").Sum(x => x.NetAmount ?? 0m), dashboard.OnlineSettled);
        Assert.Equal(10500m, dashboard.OnlinePendingSettlement); Assert.Equal(1, dashboard.GatewayCostPendingPayments);
        Assert.Equal(dashboard.CollectedOnline + dashboard.CollectedExternal - dashboard.GatewayCost, dashboard.Net);
        await Assert.ThrowsAsync<PostgresException>(() => ScalarAsync("""DELETE FROM reconciliation.run_items""", ct));
    }

    private static async Task<List<ReconciliationRunResponse>> RunAsync(HttpClient client, StartReconciliationRunRequest request) =>
        (await (await SendAsync(client, HttpMethod.Post, "/api/reconciliation/runs", request, HttpStatusCode.Created))
            .Content.ReadFromJsonAsync<List<ReconciliationRunResponse>>(TestContext.Current.CancellationToken))!;

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, string path, byte[] content, string kind, HttpStatusCode expected,
        Guid? replaces = null, string? reason = null)
    {
        var ct = TestContext.Current.CancellationToken;
        var token = (await client.GetFromJsonAsync<AntiforgeryTokenResponse>("/api/auth/antiforgery", ct))!;
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", "respuesta soporte.pdf");
        form.Add(new StringContent(kind), "kind");
        if (replaces is not null) form.Add(new StringContent(replaces.Value.ToString()), "replacesEvidenceId");
        if (reason is not null) form.Add(new StringContent(reason), "reason");
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = form };
        request.Headers.Add(token.HeaderName, token.Token);
        var response = await client.SendAsync(request, ct);
        if (response.StatusCode != expected)
            Assert.Fail($"POST {path}: expected {expected}, got {response.StatusCode}: {await response.Content.ReadAsStringAsync(ct)}");
        return response;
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
            new CreateCommercialContractRequest(null, "Club Online", new DateOnly(2026, 12, 1), null, new ContractConditionsDto(10m), null), HttpStatusCode.Created);

        var futsalCategory = await PostAsync<SportsCategoryResponse>(futsalAdmin, "/api/sports/categories", new CreateSportsCategoryRequest("Primera"));
        var hockeyCategory = await PostAsync<SportsCategoryResponse>(hockeyAdmin, "/api/sports/categories", new CreateSportsCategoryRequest("Damas"));
        var sofiaFutsal = await PostAsync<PlayerEnrollmentResponse>(futsalAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40111222", "Sofía", "Pérez", futsalCategory.Id, Guardians: [new EnrollmentGuardianRequest("Ana Pérez", "ana@example.test")]));
        var tomasFutsal = await PostAsync<PlayerEnrollmentResponse>(futsalAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40333444", "Tomás", "Pérez", futsalCategory.Id, Guardians: [new EnrollmentGuardianRequest("Ana Pérez", "ana@example.test")]));
        var lucasFutsal = await PostAsync<PlayerEnrollmentResponse>(futsalAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40777888", "Lucas", "Pérez", futsalCategory.Id, Guardians: [new EnrollmentGuardianRequest("Ana Pérez", "ana@example.test")]));
        var otherFutsal = await PostAsync<PlayerEnrollmentResponse>(futsalAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40555666", "Lucía", "Gómez", futsalCategory.Id, Email: "jugador40555666@example.test"));
        var sofiaHockey = await PostAsync<PlayerEnrollmentResponse>(hockeyAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40111222", "Sofía", "Pérez", hockeyCategory.Id, Guardians: [new EnrollmentGuardianRequest("Ana Pérez", "ana@example.test")]));
        var lucasHockey = await PostAsync<PlayerEnrollmentResponse>(hockeyAdmin, "/api/sports/enrollments", new CreatePlayerEnrollmentRequest("40777888", "Lucas", "Pérez", hockeyCategory.Id, Guardians: [new EnrollmentGuardianRequest("Ana Pérez", "ana@example.test")]));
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

        // R6.3: cada disciplina vincula su cuenta receptora (OTP + OAuth) antes de cobrar online.
        await LinkAsync(factory, futsalAdmin, "futsal-online@example.test", "seller-futsal");
        await LinkAsync(factory, hockeyAdmin, "hockey-online@example.test", "seller-hockey");
        var guardian = Client(factory);
        var start = await PostAsync<PortalAccessStartResponse>(guardian, "/api/portal/access/start", new PortalAccessStartRequest("club-online", "40111222"), HttpStatusCode.OK);
        var challenge = await PostAsync<PortalCodeResponse>(guardian, "/api/portal/access/code", new PortalCodeRequest("club-online", "40111222", start.Destinations.Single().Id), HttpStatusCode.Accepted);
        await PostAsync<PortalMeResponse>(guardian, "/api/portal/access/verify", new PortalVerifyRequest("club-online", challenge.ChallengeId, mailbox.Messages[0].Code!), HttpStatusCode.OK);
        return new Scenario(super, clubDelegate, futsalAdmin, hockeyAdmin, guardian, FeeOf(futsalFees, sofiaFutsal), FeeOf(futsalFees, tomasFutsal),
            FeeOf(hockeyFees, sofiaHockey), FeeOf(futsalFees, lucasFutsal), FeeOf(hockeyFees, lucasHockey), FeeOf(futsalFees, otherFutsal));
    }

    /// <summary>Vinculación completa: OTP al correo del administrador, autorización en el simulador y retorno OAuth.</summary>
    private static async Task<string> LinkAsync(WebApplicationFactory<Program> factory, HttpClient admin, string email, string seller, bool deny = false,
        Func<Uri, Uri>? tamper = null, HttpClient? callbackClient = null)
    {
        var authorization = await AuthorizationUrlAsync(factory, admin, email);
        var query = System.Web.HttpUtility.ParseQueryString(authorization.Query);
        var redirect = await PostAsync<SimulatedAuthorizeResponse>(admin, "/api/dev/gateway-simulator/oauth/authorize",
            new SimulatedAuthorizeRequest(query["state"], query["redirect_uri"], seller, $"{seller}@example.test", deny), HttpStatusCode.OK);
        var callback = new Uri(redirect.RedirectUrl);
        if (tamper is not null) callback = tamper(callback);
        return await CallbackAsync(callbackClient ?? admin, callback);
    }

    private static async Task<Uri> AuthorizationUrlAsync(WebApplicationFactory<Program> factory, HttpClient admin, string email)
    {
        var mailbox = (TuCuota.Api.Portal.TestEmailMailbox)factory.Services.GetRequiredService<TuCuota.Api.Portal.IEmailDelivery>();
        var started = await PostAsync<StartGatewayConnectionResponse>(admin, "/api/payments/connection/challenges", new { }, HttpStatusCode.Accepted);
        var code = mailbox.Messages.First(x => x.Type == "payment.connection.code" && x.To == email).Code!;
        var verified = await PostAsync<VerifyGatewayConnectionResponse>(admin, "/api/payments/connection/verify",
            new VerifyGatewayConnectionRequest(started.ChallengeId, code), HttpStatusCode.OK);
        return new Uri(new Uri("https://localhost"), verified.AuthorizationUrl);
    }

    /// <summary>Sigue el retorno OAuth y devuelve el resultado que ve el administrador (<c>connection=linked</c> o <c>connection_error=…</c>).</summary>
    private static async Task<string> CallbackAsync(HttpClient admin, Uri callback)
    {
        var response = await admin.GetAsync(callback.PathAndQuery, TestContext.Current.CancellationToken);
        return response.RequestMessage!.RequestUri!.Query.TrimStart('?');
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

    private WebApplicationFactory<Program> CreateFactory(string? evidenceUrl = null) => new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
    {
        if (evidenceUrl is not null)
        {
            builder.UseSetting("TuCuota:Payments:Evidence:ServiceUrl", evidenceUrl);
            builder.UseSetting("TuCuota:Payments:Evidence:Bucket", EvidenceBucket);
            builder.UseSetting("TuCuota:Payments:Evidence:AccessKey", EvidenceAccessKey);
            builder.UseSetting("TuCuota:Payments:Evidence:SecretKey", EvidenceSecretKey);
        }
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
        await SendAsync(client, HttpMethod.Post, "/api/auth/session", new LoginRequest(email, Password), HttpStatusCode.OK);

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
