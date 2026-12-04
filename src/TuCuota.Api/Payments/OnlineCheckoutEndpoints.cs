using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using TuCuota.Api.Authentication;
using TuCuota.Api.Contracts;
using TuCuota.Api.Portal;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Payments.Gateway;
using TuCuota.Modules.Payments.Persistence;
using TuCuota.Modules.Sports.Persistence;

namespace TuCuota.Api.Payments;

/// <summary>R6.1 — Pago online desde el portal (SPEC-004, SPEC-017, SPEC-019), simulador de pasarela y desglose estimado (E2).</summary>
public static class OnlineCheckoutEndpoints
{
    private const int MaxListed = 20;

    public static void MapOnlineCheckoutEndpoints(this WebApplication app)
    {
        var portal = app.MapGroup("/api/portal/checkouts").RequireAuthorization(GuardianAuthentication.Policy);
        portal.MapPost("/", CreateAsync).WithName("CreateGuardianPortalCheckout").Produces<OnlineCheckoutResponse>(201).Produces<OnlineCheckoutResponse>(200)
            .ProducesValidationProblem().Produces(400).Produces(401).Produces(409).Produces(422).Produces(503);
        portal.MapGet("/", ListAsync).WithName("ListGuardianPortalCheckouts").Produces<List<OnlineCheckoutResponse>>().Produces(401);
        portal.MapGet("/{checkoutId:guid}", GetAsync).WithName("GetGuardianPortalCheckout").Produces<OnlineCheckoutResponse>().Produces(401).Produces(404);

        app.MapGet("/api/payments/online-estimate", EstimateAsync).RequireAuthorization("ClubAdministrator").WithName("EstimateOnlineNet")
            .Produces<OnlineNetEstimateResponse>().ProducesValidationProblem().Produces(403);
        var rates = app.MapGroup("/api/payments/gateway-cost-rates").RequireAuthorization("Superadministrator");
        rates.MapGet("/", ListRatesAsync).WithName("ListGatewayCostRates").Produces<List<GatewayCostRateResponse>>().Produces(403);
        rates.MapPost("/", SetRateAsync).WithName("SetGatewayCostRate").Produces<GatewayCostRateResponse>(201).ProducesValidationProblem()
            .Produces(400).Produces(403);

        if (app.Services.GetService<IPaymentGateway>() is SimulatedPaymentGateway simulator)
        {
            // Sólo existe con el simulador: representa la página de la pasarela donde el pagador aprueba o rechaza.
            var dev = app.MapGroup("/api/dev/gateway-simulator").AllowAnonymous();
            dev.MapGet("/{reference}", (string reference) => simulator.Find(reference) is { } view ? Results.Ok(ToResponse(view)) : Results.NotFound())
                .WithName("GetSimulatedCheckout").Produces<SimulatedCheckoutResponse>().Produces(404);
            dev.MapPost("/{reference}", async (string reference, ResolveSimulatedCheckoutRequest request, HttpContext context, IAntiforgery antiforgery,
                PaymentsDbContext payments, TimeProvider clock, CancellationToken ct) =>
            {
                if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
                GatewayPaymentState? state = request.Outcome switch
                {
                    "approve" => GatewayPaymentState.Approved, "reject" => GatewayPaymentState.Rejected, "cancel" => GatewayPaymentState.Cancelled,
                    "in_process" => GatewayPaymentState.InProcess, _ => null,
                };
                if (state is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["outcome"] = ["Usá approve, reject, cancel o in_process."] });
                if (simulator.Find(reference) is null) return Results.NotFound();
                if (!simulator.Resolve(reference, state.Value, request.PaidAmount)) return Results.Conflict(new { code = "simulated_checkout_closed" });
                // Como la pasarela real, el simulador avisa el cambio con una notificación firmada (R6.2).
                if (request.Notify != false && simulator.BuildNotification(reference) is { } notification)
                    await GatewayWebhookEndpoints.IngestAsync(simulator.Provider, notification, simulator.WebhookSecret, payments, clock, ct);
                return Results.Ok(ToResponse(simulator.Find(reference)!));
            }).WithName("ResolveSimulatedCheckout").Produces<SimulatedCheckoutResponse>().ProducesValidationProblem().Produces(400).Produces(404).Produces(409);
        }
    }

    private static async Task<IResult> CreateAsync(CreatePortalCheckoutRequest request, HttpContext context, IAntiforgery antiforgery, AccessDbContext access,
        SportsDbContext sports, BillingDbContext billing, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        var service = context.RequestServices.GetService<OnlineCheckoutService>();
        if (service is null) return Results.Json(new { code = "online_payment_unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable);
        var key = context.Request.Headers[PaymentEndpoints.IdempotencyHeader].ToString().Trim();
        var feeIds = (request.FeeIds ?? []).Distinct().ToArray();
        var errors = new Dictionary<string, string[]>();
        if (key.Length is < 8 or > 100) errors[PaymentEndpoints.IdempotencyHeader] = ["Se requiere una clave idempotente de entre 8 y 100 caracteres."];
        if (feeIds.Length is 0 or > OnlineCheckoutService.MaxFees || feeIds.Contains(Guid.Empty))
            errors["feeIds"] = [$"Elegí entre 1 y {OnlineCheckoutService.MaxFees} cuotas."];
        var channel = string.IsNullOrWhiteSpace(request.Channel) ? CheckoutChannels.Redirect : request.Channel.Trim();
        if (!CheckoutChannels.All.Contains(channel)) errors["channel"] = ["Elegí Redirect o Qr."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        var (clubId, guardianId, sessionId) = GuardianPortalEndpoints.Identity(context);
        // AC-016-16: sólo cuotas pendientes de vínculos vigentes; lo ajeno no se distingue de lo inexistente.
        var view = await GuardianPortalEndpoints.LoadViewAsync(access, sports, billing, clubId, guardianId, null, feeIds, ct);
        if (view.Fees.Count != feeIds.Length || view.Fees.Any(f => f.Status != FeeStatuses.Pending))
            return Results.UnprocessableEntity(new { code = "fee_not_available" });

        var result = await service.CreateAsync(clubId, guardianId, view.Fees, key, sessionId.ToString(), context.TraceIdentifier, ct, channel);
        return result.Failure switch
        {
            CheckoutCreationFailure.None => result.Replayed ? Results.Ok(ToResponse(result.Checkout!, result.Items))
                : Results.Created($"/api/portal/checkouts/{result.Checkout!.Id}", ToResponse(result.Checkout!, result.Items)),
            CheckoutCreationFailure.MixedDisciplines => Results.UnprocessableEntity(new { code = "mixed_disciplines" }),
            CheckoutCreationFailure.MixedCurrencies => Results.UnprocessableEntity(new { code = "mixed_currencies" }),
            CheckoutCreationFailure.FeeNotAvailable => Results.UnprocessableEntity(new { code = "fee_not_available" }),
            CheckoutCreationFailure.FeeInCheckout => Results.Conflict(new { code = "fee_in_checkout" }),
            CheckoutCreationFailure.IdempotencyKeyReused => Results.Conflict(new { code = "idempotency_key_reused" }),
            CheckoutCreationFailure.ConnectionUnavailable => Results.UnprocessableEntity(new { code = "gateway_connection_unavailable" }),
            CheckoutCreationFailure.ConnectionSuspended => Results.UnprocessableEntity(new { code = "gateway_connection_suspended" }),
            CheckoutCreationFailure.ConnectionValidating => Results.UnprocessableEntity(new { code = "gateway_connection_validating" }),
            CheckoutCreationFailure.ProviderBlocked => Results.UnprocessableEntity(new { code = "gateway_provider_blocked" }),
            CheckoutCreationFailure.QrNotConfigured => Results.UnprocessableEntity(new { code = "qr_not_configured" }),
            CheckoutCreationFailure.GatewayUnavailable => Results.Json(new { code = "gateway_unavailable", checkoutId = result.Checkout!.Id },
                statusCode: StatusCodes.Status503ServiceUnavailable),
            _ => Results.StatusCode(500),
        };
    }

    private static async Task<IResult> ListAsync(HttpContext context, PaymentsDbContext payments, CancellationToken ct)
    {
        var (clubId, guardianId, _) = GuardianPortalEndpoints.Identity(context);
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, clubId, null, ct);
        var checkouts = await payments.Checkouts.AsNoTracking().Where(x => x.GuardianId == guardianId).OrderByDescending(x => x.CreatedAt).Take(MaxListed).ToListAsync(ct);
        var ids = checkouts.Select(x => x.Id).ToArray();
        var items = (await payments.CheckoutItems.AsNoTracking().Where(x => ids.Contains(x.CheckoutId)).ToListAsync(ct)).ToLookup(x => x.CheckoutId);
        await transaction.CommitAsync(ct);
        return Results.Ok(checkouts.Select(x => ToResponse(x, items[x.Id])).ToList());
    }

    /// <summary>Devuelve el checkout tras consultar su estado real a la pasarela (SPEC-019: cerrar la pantalla no cancela el pago).</summary>
    private static async Task<IResult> GetAsync(Guid checkoutId, HttpContext context, PaymentsDbContext payments, CancellationToken ct)
    {
        var (clubId, guardianId, _) = GuardianPortalEndpoints.Identity(context);
        OnlineCheckout? checkout;
        await using (var transaction = await payments.Database.BeginTransactionAsync(ct))
        {
            await OnlineCheckoutService.ScopeAsync(payments, clubId, null, ct);
            checkout = await payments.Checkouts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == checkoutId && x.GuardianId == guardianId, ct);
            await transaction.CommitAsync(ct);
        }
        if (checkout is null) return Results.NotFound();
        var service = context.RequestServices.GetService<OnlineCheckoutService>();
        if (service is not null && service.Provider == checkout.Provider)
            checkout = await service.SyncAsync(clubId, checkout.DisciplineId, checkout.Id, context.TraceIdentifier, ct) ?? checkout;
        await using var read = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, clubId, checkout.DisciplineId, ct);
        var items = await payments.CheckoutItems.AsNoTracking().Where(x => x.CheckoutId == checkout.Id).ToListAsync(ct);
        await read.CommitAsync(ct);
        return Results.Ok(ToResponse(checkout, items));
    }

    /// <summary>E2 — Desglose estimado para quien configura importes: cargo del responsable, costo estimado de pasarela y neto.</summary>
    private static async Task<IResult> EstimateAsync(decimal amount, HttpContext context, PaymentsDbContext payments, TimeProvider clock, CancellationToken ct)
    {
        if (amount <= 0 || amount > 100_000_000m || decimal.Round(amount, 2) != amount)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["amount"] = ["El importe debe ser positivo y admitir como máximo dos decimales."] });
        var gateway = context.RequestServices.GetService<IPaymentGateway>();
        var provider = gateway?.Provider ?? GatewayProviders.MercadoPago;
        var now = clock.GetUtcNow();
        var rate = await payments.GatewayCostRates.AsNoTracking().Where(x => x.Provider == provider && x.EffectiveFrom <= now)
            .OrderByDescending(x => x.EffectiveFrom).Select(x => (decimal?)x.Rate).FirstOrDefaultAsync(ct);
        var estimate = ServiceChargePolicy.Estimate(amount, rate);
        return Results.Ok(new OnlineNetEstimateResponse(provider, gateway is not null, estimate.Amount, ServiceChargePolicy.Rate, estimate.ServiceCharge,
            estimate.PayerTotal, estimate.GatewayRate, estimate.EstimatedGatewayCost, estimate.EstimatedNet));
    }

    private static async Task<IResult> ListRatesAsync(PaymentsDbContext payments, CancellationToken ct) =>
        Results.Ok((await payments.GatewayCostRates.AsNoTracking().OrderBy(x => x.Provider).ThenByDescending(x => x.EffectiveFrom).ToListAsync(ct))
            .Select(ToResponse).ToList());

    /// <summary>Nueva tasa vigente desde ahora; las anteriores quedan como historia (tabla de sólo inserción).</summary>
    private static async Task<IResult> SetRateAsync(SetGatewayCostRateRequest request, HttpContext context, IAntiforgery antiforgery, PaymentsDbContext payments,
        TimeProvider clock, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        var errors = new Dictionary<string, string[]>();
        if (request.Provider is null || !GatewayProviders.All.Contains(request.Provider)) errors["provider"] = ["Proveedor desconocido."];
        if (request.Rate is < 0 or >= 0.5m || decimal.Round(request.Rate, 4) != request.Rate) errors["rate"] = ["La tasa debe estar entre 0 y 0,5 con hasta 4 decimales."];
        if (request.Notes?.Trim().Length > 500) errors["notes"] = ["Las observaciones admiten hasta 500 caracteres."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        var rate = new GatewayCostRate
        {
            Id = Guid.NewGuid(), Provider = request.Provider!, Rate = request.Rate, EffectiveFrom = clock.GetUtcNow(),
            SetBy = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!, SetAt = clock.GetUtcNow(),
            Notes = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim(),
        };
        payments.GatewayCostRates.Add(rate);
        await payments.SaveChangesAsync(ct);
        return Results.Created($"/api/payments/gateway-cost-rates/{rate.Id}", ToResponse(rate));
    }

    private static GatewayCostRateResponse ToResponse(GatewayCostRate x) => new(x.Id, x.Provider, x.Rate, x.EffectiveFrom, x.SetBy, x.Notes);

    internal static OnlineCheckoutResponse ToResponse(OnlineCheckout x, IEnumerable<OnlineCheckoutItem> items) => new(x.Id, x.DisciplineId, x.Provider, x.Status,
        x.StatusDetail, x.Currency, x.FeesTotal, x.ServiceCharge, x.ServiceChargeRate, x.Total, x.PricedOn, x.CreatedAt, x.ExpiresAt,
        x.Status == CheckoutStatuses.Pending ? x.RedirectUrl : null, x.PaymentId, x.ResolvedAt, x.LastSyncedAt,
        items.OrderBy(i => i.Period).ThenBy(i => i.FeeId).Select(i => new OnlineCheckoutItemResponse(i.FeeId, i.EnrollmentId, i.Period, i.FeeAmount, i.LateCharge,
            i.Amount, i.ServiceCharge)).ToList(), x.Channel, x.Status == CheckoutStatuses.Pending ? x.QrData : null);

    private static SimulatedCheckoutResponse ToResponse(SimulatedCheckoutView view) => new(view.ProviderReference, view.State.ToString(), view.Request.Currency,
        view.Request.Total, view.Request.MarketplaceFee, view.Request.ExpiresAt, $"{view.Request.ReturnUrl}?checkout={view.Request.CheckoutId}",
        view.Request.Items.Select(i => new SimulatedCheckoutItemResponse(i.Title, i.Amount)).ToList());
}
