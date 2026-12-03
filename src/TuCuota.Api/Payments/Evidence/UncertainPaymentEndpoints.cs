using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TuCuota.Api.Contracts;
using TuCuota.Api.Portal;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Payments.Domain;

namespace TuCuota.Api.Payments.Evidence;

/// <summary>R6.6 — Pagos inciertos, evidencia y resolución excepcional (SPEC-019, SPEC-020; E8–E10).</summary>
public static class UncertainPaymentEndpoints
{
    private const long UploadLimit = EvidencePolicy.MaxBytes + 512 * 1024;

    public static void MapUncertainPaymentEndpoints(this WebApplication app)
    {
        // Administrador de la disciplina: consulta, aporta evidencia y la descarga. No puede liberar cuotas (AC-019-12).
        var discipline = app.MapGroup("/api/payments/uncertain").RequireAuthorization("DisciplineAdministrator");
        discipline.MapGet("/", ListOwnAsync).WithName("ListUncertainPayments").Produces<List<UncertainPaymentResponse>>().Produces(403);
        discipline.MapPost("/{checkoutId:guid}/evidence", (Guid checkoutId, IFormFile file, [FromForm] string kind, [FromForm] Guid? replacesEvidenceId,
                [FromForm] string? reason, HttpContext context, TenantContext tenant, CancellationToken ct) =>
            tenant.DisciplineId is { } disciplineId
                ? UploadAsync(tenant.ClubId, disciplineId, checkoutId, file, kind, replacesEvidenceId, reason, context, ct)
                : Task.FromResult(Results.Forbid()))
            .WithName("UploadUncertainPaymentEvidence").WithMetadata(new RequestSizeLimitAttribute(UploadLimit))
            .Produces<FinancialEvidenceResponse>(201).ProducesValidationProblem().Produces(400).Produces(403).Produces(404).Produces(409).Produces(503);
        discipline.MapPost("/evidence/{evidenceId:guid}/access", (Guid evidenceId, HttpContext context, IAntiforgery antiforgery, TenantContext tenant,
                CancellationToken ct) =>
            tenant.DisciplineId is { } disciplineId
                ? AccessAsync(tenant.ClubId, disciplineId, evidenceId, context, antiforgery, ct)
                : Task.FromResult(Results.Forbid()))
            .WithName("CreateEvidenceAccess").Produces<EvidenceAccessResponse>().Produces(400).Produces(403).Produces(404).Produces(410).Produces(503);

        // Superadministrador: todos los clubes, carga de respuestas de soporte y resolución excepcional.
        var admin = app.MapGroup("/api/admin/uncertain-payments").RequireAuthorization("Superadministrator");
        admin.MapGet("/", ListAllAsync).WithName("ListAllUncertainPayments").Produces<List<UncertainPaymentResponse>>().Produces(403);
        admin.MapPost("/{clubId:guid}/{disciplineId:guid}/{checkoutId:guid}/evidence", (Guid clubId, Guid disciplineId, Guid checkoutId, IFormFile file,
                [FromForm] string kind, [FromForm] Guid? replacesEvidenceId, [FromForm] string? reason, HttpContext context, TenantContext tenant,
                CancellationToken ct) =>
            {
                if (tenant.HasTenant) return Task.FromResult(Results.Forbid());
                tenant.SetDiscipline(clubId, disciplineId);
                return UploadAsync(clubId, disciplineId, checkoutId, file, kind, replacesEvidenceId, reason, context, ct);
            })
            .WithName("UploadUncertainPaymentEvidenceAsSuperadministrator").WithMetadata(new RequestSizeLimitAttribute(UploadLimit))
            .Produces<FinancialEvidenceResponse>(201).ProducesValidationProblem().Produces(400).Produces(403).Produces(404).Produces(409).Produces(503);
        admin.MapPost("/{clubId:guid}/{disciplineId:guid}/evidence/{evidenceId:guid}/access", (Guid clubId, Guid disciplineId, Guid evidenceId,
                HttpContext context, IAntiforgery antiforgery, TenantContext tenant, CancellationToken ct) =>
            {
                if (tenant.HasTenant) return Task.FromResult(Results.Forbid());
                tenant.SetDiscipline(clubId, disciplineId);
                return AccessAsync(clubId, disciplineId, evidenceId, context, antiforgery, ct);
            })
            .WithName("CreateEvidenceAccessAsSuperadministrator").Produces<EvidenceAccessResponse>().Produces(400).Produces(403).Produces(404).Produces(410)
            .Produces(503);
        admin.MapPost("/{clubId:guid}/{disciplineId:guid}/{checkoutId:guid}/resolve", ResolveAsync).WithName("ResolveUncertainPaymentAsUnpaid")
            .Produces<UncertainPaymentResponse>().ProducesValidationProblem().Produces(400).Produces(403).Produces(404).Produces(409).Produces(503);

        app.MapGet("/api/payments/evidence/downloads/{token}", DownloadAsync).RequireAuthorization().WithName("DownloadEvidence")
            .Produces(200, contentType: "application/octet-stream").Produces(403).Produces(404).Produces(410).Produces(503);

        var retention = app.MapGroup("/api/payments/evidence-retention").RequireAuthorization("Superadministrator");
        retention.MapGet("/", RetentionAsync).WithName("GetEvidenceRetention").Produces<EvidenceRetentionStatusResponse>().Produces(403).Produces(503);
        retention.MapPut("/", SetRetentionAsync).WithName("SetEvidenceRetention").Produces<EvidenceRetentionStatusResponse>().ProducesValidationProblem()
            .Produces(400).Produces(403).Produces(503);
    }

    private static async Task<IResult> ListOwnAsync(HttpContext context, TenantContext tenant, CancellationToken ct)
    {
        if (tenant.DisciplineId is not { } disciplineId) return Results.Forbid();
        if (context.RequestServices.GetService<UncertainPaymentService>() is not { } service) return Results.Ok(new List<UncertainPaymentResponse>());
        return Results.Ok((await service.ListAsync(tenant.ClubId, disciplineId, ct)).Select(ToResponse).ToList());
    }

    private static async Task<IResult> ListAllAsync(HttpContext context, AccessDbContext access, CancellationToken ct)
    {
        if (context.RequestServices.GetService<UncertainPaymentService>() is not { } service) return Results.Ok(new List<UncertainPaymentResponse>());
        var clubs = await access.Clubs.AsNoTracking().IgnoreQueryFilters().Select(x => x.Id).ToListAsync(ct);
        var cases = new List<UncertainPaymentResponse>();
        foreach (var clubId in clubs) cases.AddRange((await service.ListAsync(clubId, null, ct)).Select(ToResponse));
        return Results.Ok(cases.OrderBy(x => x.CreatedAt).ToList());
    }

    private static async Task<IResult> UploadAsync(Guid clubId, Guid disciplineId, Guid checkoutId, IFormFile file, string kind, Guid? replacesEvidenceId,
        string? reason, HttpContext context, CancellationToken ct)
    {
        if (context.RequestServices.GetService<EvidenceService>() is not { } service) return StorageUnavailable();
        if (file.Length > EvidencePolicy.MaxBytes) return Invalid("file", "El archivo supera los 10 MB.");
        byte[] content;
        await using (var stream = file.OpenReadStream())
        using (var buffer = new MemoryStream())
        {
            await stream.CopyToAsync(buffer, ct);
            content = buffer.ToArray();
        }
        var result = await service.UploadAsync(clubId, disciplineId, checkoutId, kind, file.FileName, content, replacesEvidenceId, reason, Actor(context), ct);
        return result.Failure switch
        {
            EvidenceUploadFailure.None => Results.Created($"/api/payments/uncertain/{checkoutId}", ToResponse(result.Evidence!)),
            EvidenceUploadFailure.CheckoutNotFound or EvidenceUploadFailure.PreviousNotFound => Results.NotFound(),
            EvidenceUploadFailure.CheckoutNotUncertain => Results.Conflict(new { code = "checkout_not_uncertain" }),
            EvidenceUploadFailure.PreviousNotCurrent => Results.Conflict(new { code = "evidence_already_replaced" }),
            EvidenceUploadFailure.InvalidKind => Invalid("kind", "Elegí respuesta del soporte del proveedor o reporte de actividad de la cuenta."),
            EvidenceUploadFailure.Empty => Invalid("file", "El archivo está vacío."),
            EvidenceUploadFailure.TooLarge => Invalid("file", "El archivo supera los 10 MB."),
            EvidenceUploadFailure.UnsupportedType => Invalid("file", "Sólo se aceptan archivos PDF, JPG o PNG."),
            EvidenceUploadFailure.ReasonRequired => Invalid("reason", "Indicá el motivo de la corrección (3 a 500 caracteres)."),
            _ => Results.StatusCode(500),
        };
    }

    private static async Task<IResult> AccessAsync(Guid clubId, Guid disciplineId, Guid evidenceId, HttpContext context, IAntiforgery antiforgery,
        CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (context.RequestServices.GetService<EvidenceService>() is not { } service) return StorageUnavailable();
        var access = await service.CreateAccessAsync(clubId, disciplineId, evidenceId, Actor(context), ct);
        return access.Failure switch
        {
            EvidenceAccessFailure.None => Results.Ok(new EvidenceAccessResponse($"/api/payments/evidence/downloads/{access.Token}", access.ExpiresAt!.Value)),
            EvidenceAccessFailure.FileDeleted => Results.Json(new { code = "evidence_file_deleted" }, statusCode: StatusCodes.Status410Gone),
            _ => Results.NotFound(),
        };
    }

    private static async Task<IResult> DownloadAsync(string token, HttpContext context, TenantContext tenant, CancellationToken ct)
    {
        if (context.RequestServices.GetService<EvidenceService>() is not { } service) return StorageUnavailable();
        if (string.IsNullOrWhiteSpace(token) || token.Length > 100) return Results.NotFound();
        var download = await service.DownloadAsync(token, Actor(context), tenant.HasTenant ? tenant.ClubId : null, tenant.DisciplineId, ct);
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return download.Failure switch
        {
            EvidenceAccessFailure.None => Results.File(download.Content!, download.Evidence!.ContentType, download.Evidence.FileName),
            EvidenceAccessFailure.Expired or EvidenceAccessFailure.FileDeleted => Results.Json(new { code = "evidence_access_expired" },
                statusCode: StatusCodes.Status410Gone),
            EvidenceAccessFailure.Forbidden => Results.Forbid(),
            EvidenceAccessFailure.Corrupted => Results.Json(new { code = "evidence_unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable),
            _ => Results.NotFound(),
        };
    }

    private static async Task<IResult> ResolveAsync(Guid clubId, Guid disciplineId, Guid checkoutId, ResolveUncertainPaymentRequest request, HttpContext context,
        IAntiforgery antiforgery, TenantContext tenant, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (tenant.HasTenant) return Results.Forbid();
        if (context.RequestServices.GetService<EvidenceService>() is null || context.RequestServices.GetService<UncertainPaymentService>() is not { } service)
            return StorageUnavailable();
        tenant.SetDiscipline(clubId, disciplineId);
        var result = await service.ResolveAsUnpaidAsync(clubId, disciplineId, checkoutId, request.Justification, request.OperationReference,
            request.EvidenceIds, Actor(context), ct);
        return result.Failure switch
        {
            ResolutionFailure.None => Results.Ok((await service.ListAsync(clubId, disciplineId, ct)).Where(x => x.Checkout.Id == checkoutId).Select(ToResponse).Single()),
            ResolutionFailure.NotFound => Results.NotFound(),
            ResolutionFailure.NotUncertain => Results.Conflict(new { code = "checkout_not_uncertain" }),
            ResolutionFailure.OfficialPaymentConfirmed => Results.Conflict(new { code = "official_payment_confirmed" }),
            ResolutionFailure.GatewayUnavailable => Results.Json(new { code = "gateway_unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable),
            ResolutionFailure.JustificationRequired => Invalid("justification", "Justificá la resolución (20 a 2000 caracteres)."),
            ResolutionFailure.EvidenceRequired => Invalid("evidenceIds", "Elegí al menos una evidencia del proveedor."),
            ResolutionFailure.EvidenceInvalid => Invalid("evidenceIds", "Sólo vale evidencia vigente de esta operación."),
            ResolutionFailure.ReferenceMismatch => Invalid("operationReference", "La referencia no corresponde a esta operación."),
            _ => Results.StatusCode(500),
        };
    }

    private static async Task<IResult> RetentionAsync(HttpContext context, CancellationToken ct)
    {
        if (context.RequestServices.GetService<EvidenceService>() is not { } service) return StorageUnavailable();
        return Results.Ok(await RetentionStatusAsync(service, ct));
    }

    private static async Task<IResult> SetRetentionAsync(SetEvidenceRetentionRequest request, HttpContext context, IAntiforgery antiforgery, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (context.RequestServices.GetService<EvidenceService>() is not { } service) return StorageUnavailable();
        var reason = (request.Reason ?? string.Empty).Trim();
        var errors = new Dictionary<string, string[]>();
        if (request.Years is < EvidencePolicy.MinRetentionYears or > EvidencePolicy.MaxRetentionYears)
            errors["years"] = [$"Entre {EvidencePolicy.MinRetentionYears} y {EvidencePolicy.MaxRetentionYears} años."];
        if (reason.Length is < 3 or > 500) errors["reason"] = ["Indicá el motivo (3 a 500 caracteres)."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        await service.SetRetentionAsync(request.Years, reason, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!, ct);
        return Results.Ok(await RetentionStatusAsync(service, ct));
    }

    private static async Task<EvidenceRetentionStatusResponse> RetentionStatusAsync(EvidenceService service, CancellationToken ct)
    {
        static EvidenceRetentionResponse Map(EvidenceRetentionSetting x) => new(x.Years, x.Reason, x.SetBy, x.Id == Guid.Empty ? null : x.SetAt);
        return new(Map(await service.RetentionAsync(ct)), (await service.RetentionHistoryAsync(ct)).Select(Map).ToList());
    }

    private static PaymentsActor Actor(HttpContext context) => new(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        context.User.FindFirstValue(ClaimTypes.Role) ?? "unknown", context.User.FindFirstValue("session_id"), context.TraceIdentifier);

    private static IResult Invalid(string field, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static IResult StorageUnavailable() => Results.Json(new { code = "evidence_storage_unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable);

    private static UncertainPaymentResponse ToResponse(UncertainCase x) => new(x.Checkout.Id, x.Checkout.ClubId, x.Checkout.DisciplineId, x.Checkout.Provider,
        x.Checkout.Status, x.Checkout.StatusDetail, CheckoutReference.Format(x.Checkout.ClubId, x.Checkout.Id), x.Checkout.ProviderReference,
        x.Checkout.ProviderPaymentId, x.Checkout.Total, x.Checkout.Currency, x.Checkout.CreatedAt, x.Checkout.UncertainSince, x.Checkout.UncertainAlertedAt,
        x.Items.Select(i => new UncertainPaymentItemResponse(i.FeeId, i.Period, i.Amount)).ToList(), x.Evidence.Select(ToResponse).ToList(),
        x.Resolution is { } r ? new UncertainResolutionResponse(r.Id, r.OperationReference, r.Justification, [.. r.EvidenceIds], [.. r.FeeIds],
            r.ProviderStateAtResolution, r.ResolvedBy, r.ResolvedAt, r.FlaggedAt, r.FlagReason) : null,
        x.Discrepancies.Select(d => new PaymentDiscrepancyResponse(d.Id, d.Kind, d.ProviderPaymentId, d.Amount, d.Detail, d.DetectedAt, d.Status)).ToList());

    private static FinancialEvidenceResponse ToResponse(FinancialEvidence x) => new(x.Id, x.CheckoutId, x.RootId, x.PreviousVersionId, x.Version, x.Kind,
        x.FileName, x.ContentType, x.SizeBytes, x.Sha256, x.CorrectionReason, x.UploadedBy, x.UploadedByRole, x.UploadedAt, x.ReplacedAt, x.ReplacedById,
        x.FileDeletedAt);
}
