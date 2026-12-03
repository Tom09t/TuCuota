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
            .Produces<StartGatewayConnectionResponse>(202).Produces(400).Produces(403).Produces(429).Produces(503);
        group.MapPost("/verify", VerifyAsync).RequireAuthorization("DisciplineAdministrator").WithName("VerifyGatewayConnection")
            .Produces<VerifyGatewayConnectionResponse>().Produces(400).Produces(403).Produces(503);
        group.MapGet("/callback", CallbackAsync).RequireAuthorization("DisciplineAdministrator").WithName("CompleteGatewayConnection")
            .Produces(302).Produces(403);
        group.MapPost("/revoke", RevokeAsync).RequireAuthorization("DisciplineAdministrator").WithName("RevokeGatewayConnection")
            .Produces<GatewayConnectionStatusResponse>().ProducesValidationProblem().Produces(400).Produces(403).Produces(404).Produces(503);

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
        if (service is null) return Results.Ok(new GatewayConnectionStatusResponse(false, null, false, false, null, []));
        return Results.Ok(await BuildStatusAsync(service, context, tenant.ClubId, disciplineId, ct));
    }

    private static async Task<GatewayConnectionStatusResponse> BuildStatusAsync(GatewayConnectionService service, HttpContext context, Guid clubId, Guid disciplineId,
        CancellationToken ct)
    {
        var history = await service.HistoryAsync(clubId, disciplineId, ct);
        var active = history.FirstOrDefault(x => x.Status == ConnectionStatuses.Active && x.Provider == service.Provider);
        return new GatewayConnectionStatusResponse(true, service.Provider, active is not null, context.User.IsInRole("DisciplineAdministrator"),
            active is null ? null : ToResponse(active), history.Select(ToResponse).ToList());
    }

    private static async Task<IResult> StartAsync(HttpContext context, IAntiforgery antiforgery, TenantContext tenant, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (tenant.DisciplineId is not { } disciplineId) return Results.Forbid();
        if (context.RequestServices.GetService<GatewayConnectionService>() is not { } service) return Unavailable();
        var result = await service.StartAsync(tenant.ClubId, disciplineId, AdministratorId(context), context.User.FindFirstValue(ClaimTypes.Email)!,
            context.User.FindFirstValue("session_id"), context.TraceIdentifier, ct);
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

    private static string AdministratorId(HttpContext context) => context.User.FindFirstValue(ClaimTypes.NameIdentifier)!;

    private static IResult Unavailable() => Results.Json(new { code = "online_payment_unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable);

    private static GatewayConnectionResponse ToResponse(GatewayConnection x) => new(x.Id, x.Provider, x.Status, x.SellerAccountId, x.SellerLabel, x.TokenExpiresAt,
        x.LastRefreshedAt, x.ActivatedAt, x.ActivatedBy, x.EndedAt, x.EndReason);
}
