using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Options;
using TuCuota.Api.Contracts;
using TuCuota.Api.Portal;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Payments.Gateway;

namespace TuCuota.Api.Payments;

/// <summary>R6.3 — Vinculación de la cuenta receptora de cada disciplina (SPEC-017; E4–E6).</summary>
public static class GatewayConnectionEndpoints
{
    public const string CallbackPath = "/api/payments/connection/callback";

    public static void MapGatewayConnectionEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/payments/connection").RequireAuthorization("ClubAdministrator");
        group.MapGet("/", StatusAsync).WithName("GetGatewayConnection").Produces<GatewayConnectionStatusResponse>().Produces(403);
        group.MapPost("/challenges", StartAsync).RequireAuthorization("DisciplineAdministrator").WithName("StartGatewayConnection")
            .Produces<StartGatewayConnectionResponse>(202).Produces(400).Produces(403).Produces(409).Produces(429).Produces(503);
        group.MapPost("/verify", VerifyAsync).RequireAuthorization("DisciplineAdministrator").WithName("VerifyGatewayConnection")
            .Produces<VerifyGatewayConnectionResponse>().Produces(400).Produces(403).Produces(503);
        group.MapGet("/callback", CallbackAsync).RequireAuthorization("DisciplineAdministrator").WithName("CompleteGatewayConnection")
            .Produces(302).Produces(403);
        group.MapPost("/qr", ConfigureQrAsync).RequireAuthorization("DisciplineAdministrator").WithName("ConfigureGatewayQr")
            .Produces<GatewayConnectionStatusResponse>().ProducesValidationProblem().Produces(400).Produces(403).Produces(404).Produces(422).Produces(503);
        group.MapPost("/revoke", RevokeAsync).RequireAuthorization("DisciplineAdministrator").WithName("RevokeGatewayConnection")
            .Produces<GatewayConnectionStatusResponse>().ProducesValidationProblem().Produces(400).Produces(403).Produces(404).Produces(503);

        var providers = app.MapGroup("/api/payments/providers").RequireAuthorization("Superadministrator");
        providers.MapGet("/current", ProviderStatusAsync).WithName("GetGatewayProvider").Produces<GatewayProviderStatusResponse>().Produces(403).Produces(503);
        providers.MapPut("/current", SetProviderAsync).WithName("SetGatewayProvider").Produces<GatewayProviderStatusResponse>().ProducesValidationProblem()
            .Produces(400).Produces(403).Produces(503);

        if (app.Services.GetService<IPaymentGateway>() is SimulatedPaymentGateway simulator)
        {
            var dev = app.MapGroup("/api/dev/gateway-simulator/oauth").AllowAnonymous();
            // Representa la pantalla de la pasarela donde la persona inicia sesión con su cuenta y autoriza a TuCuota.
            dev.MapPost("/authorize", async (SimulatedAuthorizeRequest request, HttpContext context, IAntiforgery antiforgery,
                IOptions<OnlineCheckoutOptions> options) =>
            {
                if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
                var seller = (request.SellerAccountId ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(request.State) || seller.Length is 0 or > 100 || !seller.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_'))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["sellerAccountId"] = ["Indicá un identificador de cuenta simulada."] });
                // Sólo vuelve a la URL de retorno de TuCuota: el simulador no sirve como redirector abierto.
                if (request.RedirectUri != RedirectUri(context, options.Value))
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["redirectUri"] = ["URL de retorno desconocida."] });
                return Results.Ok(new SimulatedAuthorizeResponse(simulator.Authorize(request.State, request.RedirectUri, seller,
                    string.IsNullOrWhiteSpace(request.SellerLabel) ? null : request.SellerLabel.Trim(), request.Deny)));
            }).WithName("AuthorizeSimulatedSeller").Produces<SimulatedAuthorizeResponse>().ProducesValidationProblem().Produces(400);
            // Simula que la cuenta desvincula a TuCuota desde la pasarela.
            // Simula que la cuenta deja de poder cobrar (o lo recupera) para probar el monitoreo (R6.5).
            dev.MapPost("/sellers/{sellerAccountId}/can-collect", async (string sellerAccountId, SimulatedSellerHealthRequest request, HttpContext context,
                IAntiforgery antiforgery) =>
            {
                if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
                simulator.SetSellerCanCollect(sellerAccountId, request.CanCollect);
                return Results.NoContent();
            }).WithName("SetSimulatedSellerHealth").Produces(204).Produces(400);
            dev.MapPost("/sellers/{sellerAccountId}/revoke", async (string sellerAccountId, HttpContext context, IAntiforgery antiforgery) =>
            {
                if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
                simulator.RevokeSeller(sellerAccountId);
                return Results.NoContent();
            }).WithName("RevokeSimulatedSeller").Produces(204).Produces(400);
        }
    }

    internal static string RedirectUri(HttpContext context, OnlineCheckoutOptions options)
    {
        var origin = string.IsNullOrWhiteSpace(options.PublicBaseUrl) ? $"{context.Request.Scheme}://{context.Request.Host}" : options.PublicBaseUrl.TrimEnd('/');
        return origin + CallbackPath;
    }

    private static async Task<IResult> StatusAsync(HttpContext context, TenantContext tenant, CancellationToken ct)
    {
        if (tenant.DisciplineId is not { } disciplineId) return Results.Forbid();
        var service = context.RequestServices.GetService<GatewayConnectionService>();
        if (service is null) return Results.Ok(new GatewayConnectionStatusResponse(false, null, false, false, null, [], "online_payment_unavailable", false));
        return Results.Ok(await BuildStatusAsync(service, context, tenant.ClubId, disciplineId, ct));
    }

    private static async Task<GatewayConnectionStatusResponse> BuildStatusAsync(GatewayConnectionService service, HttpContext context, Guid clubId, Guid disciplineId,
        CancellationToken ct)
    {
        var history = await service.HistoryAsync(clubId, disciplineId, ct);
        var active = history.FirstOrDefault(x => x.Status == ConnectionStatuses.Active && x.Provider == service.Provider);
        var availability = await service.AvailabilityAsync(clubId, disciplineId, ct);
        var setting = await service.ProviderSettingAsync(ct);
        return new GatewayConnectionStatusResponse(true, service.Provider, availability.Connection is not null, context.User.IsInRole("DisciplineAdministrator"),
            active is null ? null : ToResponse(active), history.Select(ToResponse).ToList(), availability.Reason,
            setting.CatalogEnabled && setting.GlobalBlock == ProviderBlocks.None, setting.GlobalBlock);
    }

    private static async Task<IResult> StartAsync(HttpContext context, IAntiforgery antiforgery, TenantContext tenant, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (tenant.DisciplineId is not { } disciplineId) return Results.Forbid();
        if (context.RequestServices.GetService<GatewayConnectionService>() is not { } service) return Unavailable();
        var result = await service.StartAsync(tenant.ClubId, disciplineId, AdministratorId(context), context.User.FindFirstValue(ClaimTypes.Email)!,
            context.User.FindFirstValue("session_id"), context.TraceIdentifier, ct);
        if (result.Failure == ConnectionStartFailure.ProviderUnavailable) return Results.Conflict(new { code = "provider_not_available" });
        if (result.Failure == ConnectionStartFailure.Throttled)
        {
            context.Response.Headers.RetryAfter = result.ResendAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return Results.Json(new { code = "too_many_codes" }, statusCode: StatusCodes.Status429TooManyRequests);
        }
        return Results.Accepted(value: new StartGatewayConnectionResponse(result.ChallengeId, result.ExpiresInSeconds, result.ResendAfterSeconds, result.MaskedEmail));
    }

    private static async Task<IResult> VerifyAsync(VerifyGatewayConnectionRequest request, HttpContext context, IAntiforgery antiforgery, TenantContext tenant,
        IOptions<OnlineCheckoutOptions> options, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (tenant.DisciplineId is not { } disciplineId) return Results.Forbid();
        if (context.RequestServices.GetService<GatewayConnectionService>() is not { } service) return Unavailable();
        var url = await service.VerifyAsync(tenant.ClubId, disciplineId, AdministratorId(context), request.ChallengeId, (request.Code ?? string.Empty).Trim(),
            RedirectUri(context, options.Value), context.User.FindFirstValue("session_id"), context.TraceIdentifier, ct);
        return url is null ? Results.BadRequest(new { code = "invalid_code" }) : Results.Ok(new VerifyGatewayConnectionResponse(url));
    }

    /// <summary>Retorno desde la pasarela. Siempre redirige a la pantalla de administración con el resultado, sin datos sensibles.</summary>
    private static async Task<IResult> CallbackAsync(string? code, string? state, string? error, HttpContext context, TenantContext tenant,
        IOptions<OnlineCheckoutOptions> options, CancellationToken ct)
    {
        if (tenant.DisciplineId is not { } disciplineId) return Results.Forbid();
        var back = options.Value.ConnectionReturnPath;
        if (context.RequestServices.GetService<GatewayConnectionService>() is not { } service) return Results.Redirect($"{back}?connection_error=online_payment_unavailable");
        var result = await service.CompleteAsync(tenant.ClubId, disciplineId, AdministratorId(context), context.User.FindFirstValue(ClaimTypes.Email)!, state, code,
            error, RedirectUri(context, options.Value), context.User.FindFirstValue("session_id"), context.TraceIdentifier, ct);
        return Results.Redirect(result.Succeeded ? $"{back}?connection=linked" : $"{back}?connection_error={Uri.EscapeDataString(result.Error!)}");
    }

    private static async Task<IResult> RevokeAsync(RevokeGatewayConnectionRequest request, HttpContext context, IAntiforgery antiforgery, TenantContext tenant,
        CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (tenant.DisciplineId is not { } disciplineId) return Results.Forbid();
        if (context.RequestServices.GetService<GatewayConnectionService>() is not { } service) return Unavailable();
        var reason = (request.Reason ?? string.Empty).Trim();
        if (reason.Length is < 3 or > 500)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["Indicá el motivo (3 a 500 caracteres)."] });
        var ended = await service.RevokeAsync(tenant.ClubId, disciplineId, AdministratorId(context), context.User.FindFirstValue(ClaimTypes.Email)!, reason,
            context.User.FindFirstValue("session_id"), context.TraceIdentifier, ct);
        if (ended is null) return Results.NotFound();
        return Results.Ok(await BuildStatusAsync(service, context, tenant.ClubId, disciplineId, ct));
    }

    /// <summary>Pago con QR: alta de sucursal y caja en la cuenta vigente con el domicilio que carga el administrador de la disciplina.</summary>
    private static async Task<IResult> ConfigureQrAsync(ConfigureQrRequest request, HttpContext context, IAntiforgery antiforgery, TenantContext tenant,
        CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (tenant.DisciplineId is not { } disciplineId) return Results.Forbid();
        if (context.RequestServices.GetService<GatewayConnectionService>() is not { } service) return Unavailable();
        var errors = new Dictionary<string, string[]>();
        string Field(string? value, string key, int max, string message)
        {
            var text = (value ?? string.Empty).Trim();
            if (text.Length == 0 || text.Length > max) errors[key] = [message];
            return text;
        }
        var name = Field(request.Name, "name", 60, "Indicá el nombre de la sucursal (hasta 60 caracteres).");
        var street = Field(request.StreetName, "streetName", 100, "Indicá la calle (hasta 100 caracteres).");
        var number = Field(request.StreetNumber, "streetNumber", 10, "Indicá la altura (hasta 10 caracteres).");
        var city = Field(request.CityName, "cityName", 60, "Indicá la localidad (hasta 60 caracteres).");
        var state = Field(request.StateName, "stateName", 60, "Indicá la provincia (hasta 60 caracteres).");
        if (request.Latitude is < -90 or > 90) errors["latitude"] = ["Latitud entre -90 y 90."];
        if (request.Longitude is < -180 or > 180) errors["longitude"] = ["Longitud entre -180 y 180."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        var (failure, _) = await service.ConfigureQrAsync(tenant.ClubId, disciplineId, AdministratorId(context),
            new QrLocation(name, street, number, city, state, request.Latitude, request.Longitude), context.User.FindFirstValue("session_id"),
            context.TraceIdentifier, ct);
        return failure switch
        {
            QrConfigurationFailure.None => Results.Ok(await BuildStatusAsync(service, context, tenant.ClubId, disciplineId, ct)),
            QrConfigurationFailure.NoActiveConnection => Results.NotFound(),
            QrConfigurationFailure.GatewayRejected => Results.UnprocessableEntity(new { code = "qr_rejected_by_gateway" }),
            _ => Results.Json(new { code = "gateway_unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable),
        };
    }

    private static async Task<IResult> ProviderStatusAsync(HttpContext context, CancellationToken ct)
    {
        if (context.RequestServices.GetService<GatewayConnectionService>() is not { } service) return Unavailable();
        return Results.Ok(await BuildProviderStatusAsync(service, ct));
    }

    private static async Task<GatewayProviderStatusResponse> BuildProviderStatusAsync(GatewayConnectionService service, CancellationToken ct) =>
        new(ToResponse(await service.ProviderSettingAsync(ct)), (await service.ProviderSettingHistoryAsync(ct)).Select(ToResponse).ToList());

    private static async Task<IResult> SetProviderAsync(SetGatewayProviderSettingRequest request, HttpContext context, IAntiforgery antiforgery, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (context.RequestServices.GetService<GatewayConnectionService>() is not { } service) return Unavailable();
        var errors = new Dictionary<string, string[]>();
        var block = request.GlobalBlock ?? string.Empty;
        if (!ProviderBlocks.All.Contains(block)) errors["globalBlock"] = ["Indicá None, Commercial u Operational."];
        // Límites técnicos (SPEC-018): no verificar más seguido de lo que admite la API ni dejar cuentas sin verificar más de un día.
        if (request.MonitorIntervalMinutes is < 5 or > 1440) errors["monitorIntervalMinutes"] = ["Entre 5 y 1440 minutos."];
        if (request.FailureThreshold is < 1 or > 10) errors["failureThreshold"] = ["Entre 1 y 10 fallas."];
        if (request.UncertainAlertHours is < 1 or > 720) errors["uncertainAlertHours"] = ["Entre 1 y 720 horas."];
        var reason = (request.Reason ?? string.Empty).Trim();
        if (reason.Length is < 3 or > 500) errors["reason"] = ["Indicá el motivo (3 a 500 caracteres)."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        await service.SetProviderSettingAsync(request.CatalogEnabled, block, request.MonitorIntervalMinutes, request.FailureThreshold, request.UncertainAlertHours, reason,
            AdministratorId(context), ct);
        return Results.Ok(await BuildProviderStatusAsync(service, ct));
    }

    private static GatewayProviderSettingResponse ToResponse(GatewayProviderSetting x) => new(x.Id == Guid.Empty ? null : x.Id, x.Provider, x.CatalogEnabled,
        x.GlobalBlock, x.MonitorIntervalMinutes, x.FailureThreshold, x.RevalidateSince, x.Reason, x.SetBy, x.Id == Guid.Empty ? null : x.SetAt,
        x.UncertainAlertHours);

    private static string AdministratorId(HttpContext context) => context.User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private static IResult Unavailable() => Results.Json(new { code = "online_payment_unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable);

    private static GatewayConnectionResponse ToResponse(GatewayConnection x) => new(x.Id, x.Provider, x.Status, x.SellerAccountId, x.SellerLabel, x.TokenExpiresAt,
        x.LastRefreshedAt, x.ActivatedAt, x.ActivatedBy, x.EndedAt, x.EndReason, x.Health, x.ConsecutiveFailures, x.LastCheckedAt, x.LastCheckError,
        x.HealthChangedAt, x.QrPosExternalId is not null, x.QrAddress, x.QrConfiguredAt);
}
