using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using TuCuota.Api.Contracts;
using TuCuota.Api.Portal;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Notifications.Domain;
using TuCuota.Modules.Reconciliation.Domain;

namespace TuCuota.Api.Reconciliation;

/// <summary>R6.7 — Conciliación esencial, alertas e incidentes (SPEC-009, SPEC-010, SPEC-014; E11–E13).</summary>
public static class ReconciliationEndpoints
{
    public static void MapReconciliationEndpoints(this WebApplication app)
    {
        // Administrador de la disciplina (su disciplina) y delegado (todo su club, sólo lectura: AC-009-10, AC-010-12).
        var tenant = app.MapGroup("/api/reconciliation").RequireAuthorization("ClubAdministrator");
        tenant.MapGet("/settlements", (HttpContext c, TenantContext t, CancellationToken ct) => ReadAsync(c, t.ClubId, t.DisciplineId, (s, club, d) =>
            s.SettlementsAsync(club, d, ct), ToResponse)).WithName("ListSettlements").Produces<List<OnlineSettlementResponse>>();
        tenant.MapGet("/differences", (HttpContext c, TenantContext t, CancellationToken ct) => ReadAsync(c, t.ClubId, t.DisciplineId, (s, club, d) =>
            s.DifferencesAsync(club, d, ct), ToResponse)).WithName("ListReconciliationDifferences").Produces<List<ReconciliationDifferenceResponse>>();
        tenant.MapGet("/runs", (HttpContext c, TenantContext t, CancellationToken ct) => ReadAsync(c, t.ClubId, t.DisciplineId, (s, club, d) =>
            s.RunsAsync(club, d, ct), ToResponse)).WithName("ListReconciliationRuns").Produces<List<ReconciliationRunResponse>>();
        tenant.MapGet("/runs/{runId:guid}/items", (Guid runId, HttpContext c, TenantContext t, CancellationToken ct) => ReadAsync(c, t.ClubId, t.DisciplineId,
            (s, club, d) => s.RunItemsAsync(club, d, runId, ct), ToResponse)).WithName("ListReconciliationRunItems").Produces<List<ReconciliationRunItemResponse>>();
        tenant.MapGet("/resolution-types", async (HttpContext c, CancellationToken ct) =>
            c.RequestServices.GetService<ReconciliationService>() is { } s
                ? Results.Ok((await s.ResolutionTypesAsync(false, ct)).Select(ToResponse).ToList())
                : Results.Ok(new List<ResolutionTypeResponse>()))
            .WithName("ListActiveResolutionTypes").Produces<List<ResolutionTypeResponse>>();
        tenant.MapPost("/runs", StartOwnRunAsync).WithName("StartReconciliationRun")
            .Produces<List<ReconciliationRunResponse>>(201).ProducesValidationProblem().Produces(400).Produces(403).Produces(404).Produces(409).Produces(503);
        tenant.MapPost("/differences/{id:guid}/review", (Guid id, HttpContext c, IAntiforgery a, TenantContext t, CancellationToken ct) =>
            ChangeAsync(c, a, t, (s, club, d, actor) => s.StartReviewAsync(club, d, id, actor, ct), ct))
            .WithName("StartDifferenceReview").Produces<ReconciliationDifferenceResponse>().Produces(400).Produces(403).Produces(404).Produces(409);
        tenant.MapPost("/differences/{id:guid}/resolve", (Guid id, ResolveDifferenceRequest request, HttpContext c, IAntiforgery a, TenantContext t,
                CancellationToken ct) =>
            ChangeAsync(c, a, t, (s, club, d, actor) => s.ResolveAsync(club, d, id, request.ResolutionTypeId, request.Reason, actor, ct), ct))
            .WithName("ResolveDifference").Produces<ReconciliationDifferenceResponse>().ProducesValidationProblem().Produces(400).Produces(403).Produces(404)
            .Produces(409);

        // Superadministrador: visibilidad global, ejecución en cualquier ámbito, reapertura, catálogo y configuración.
        var admin = app.MapGroup("/api/admin/reconciliation").RequireAuthorization("Superadministrator");
        admin.MapGet("/{clubId:guid}/settlements", (Guid clubId, Guid? disciplineId, HttpContext c, CancellationToken ct) => ReadAsync(c, clubId, disciplineId,
            (s, club, d) => s.SettlementsAsync(club, d, ct), ToResponse)).WithName("ListClubSettlements").Produces<List<OnlineSettlementResponse>>();
        admin.MapGet("/{clubId:guid}/differences", (Guid clubId, Guid? disciplineId, HttpContext c, CancellationToken ct) => ReadAsync(c, clubId, disciplineId,
            (s, club, d) => s.DifferencesAsync(club, d, ct), ToResponse)).WithName("ListClubReconciliationDifferences")
            .Produces<List<ReconciliationDifferenceResponse>>();
        admin.MapGet("/{clubId:guid}/runs", (Guid clubId, Guid? disciplineId, HttpContext c, CancellationToken ct) => ReadAsync(c, clubId, disciplineId,
            (s, club, d) => s.RunsAsync(club, d, ct), ToResponse)).WithName("ListClubReconciliationRuns").Produces<List<ReconciliationRunResponse>>();
        admin.MapPost("/{clubId:guid}/runs", StartAnyRunAsync).WithName("StartReconciliationRunAsSuperadministrator")
            .Produces<List<ReconciliationRunResponse>>(201).ProducesValidationProblem().Produces(400).Produces(403).Produces(404).Produces(409).Produces(503);
        admin.MapPost("/{clubId:guid}/differences/{id:guid}/reopen", ReopenAsync).WithName("ReopenDifference")
            .Produces<ReconciliationDifferenceResponse>(201).ProducesValidationProblem().Produces(400).Produces(404).Produces(409).Produces(503);
        admin.MapGet("/resolution-types", async (HttpContext c, CancellationToken ct) =>
            c.RequestServices.GetService<ReconciliationService>() is { } s
                ? Results.Ok((await s.ResolutionTypesAsync(true, ct)).Select(ToResponse).ToList())
                : Results.Ok(new List<ResolutionTypeResponse>()))
            .WithName("ListResolutionTypes").Produces<List<ResolutionTypeResponse>>();
        admin.MapGet("/resolution-types/changes", async (HttpContext c, CancellationToken ct) =>
            c.RequestServices.GetService<ReconciliationService>() is { } s
                ? Results.Ok((await s.ResolutionTypeChangesAsync(ct)).Select(x => new ResolutionTypeChangeResponse(x.ResolutionTypeId, x.ChangedBy, x.ChangedAt,
                    x.Before, x.After)).ToList())
                : Results.Ok(new List<ResolutionTypeChangeResponse>()))
            .WithName("ListResolutionTypeChanges").Produces<List<ResolutionTypeChangeResponse>>();
        admin.MapPost("/resolution-types", (SaveResolutionTypeRequest request, HttpContext c, IAntiforgery a, CancellationToken ct) =>
            SaveTypeAsync(null, request, c, a, ct)).WithName("CreateResolutionType")
            .Produces<ResolutionTypeResponse>(201).ProducesValidationProblem().Produces(400).Produces(409).Produces(503);
        admin.MapPut("/resolution-types/{id:guid}", (Guid id, SaveResolutionTypeRequest request, HttpContext c, IAntiforgery a, CancellationToken ct) =>
            SaveTypeAsync(id, request, c, a, ct)).WithName("UpdateResolutionType")
            .Produces<ResolutionTypeResponse>().ProducesValidationProblem().Produces(400).Produces(404).Produces(409).Produces(503);
        admin.MapGet("/settings", SettingsAsync).WithName("GetReconciliationSettings").Produces<ReconciliationSettingsStatusResponse>().Produces(503);
        admin.MapPut("/settings", SetSettingsAsync).WithName("SetReconciliationSettings")
            .Produces<ReconciliationSettingsStatusResponse>().ProducesValidationProblem().Produces(400).Produces(503);
        admin.MapPost("/{clubId:guid}/incidents/{incidentId:guid}/resolve", ResolveIncidentAsync).WithName("ResolveIncident")
            .Produces(204).ProducesValidationProblem().Produces(400).Produces(404);

        // Notificaciones internas del usuario autenticado (sin correo; SPEC-013/014).
        var notices = app.MapGroup("/api/notifications/internal").RequireAuthorization();
        notices.MapGet("/", ListNoticesAsync).WithName("ListInternalNotifications").Produces<List<InternalNotificationResponse>>();
        notices.MapPost("/{id:guid}/read", ReadNoticeAsync).WithName("MarkInternalNotificationRead").Produces(204).Produces(400).Produces(404);
    }

    private static async Task<IResult> ReadAsync<T, TResponse>(HttpContext context, Guid clubId, Guid? disciplineId,
        Func<ReconciliationService, Guid, Guid?, Task<List<T>>> read, Func<T, TResponse> map)
    {
        if (context.RequestServices.GetService<ReconciliationService>() is not { } service) return Results.Ok(new List<TResponse>());
        if (clubId == Guid.Empty) return Results.Forbid();
        return Results.Ok((await read(service, clubId, disciplineId)).Select(map).ToList());
    }

    private static async Task<IResult> StartOwnRunAsync(StartReconciliationRunRequest request, HttpContext context, IAntiforgery antiforgery, TenantContext tenant,
        CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        // AC-010-12: el delegado sólo consulta. AC-010-10: el administrador no puede incluir otra disciplina.
        if (tenant.DisciplineId is not { } disciplineId || !context.User.IsInRole("DisciplineAdministrator")) return Results.Forbid();
        if (request.DisciplineId is { } other && other != disciplineId) return Results.Forbid();
        return await StartAsync(tenant.ClubId, disciplineId, request, context, ct);
    }

    private static async Task<IResult> StartAnyRunAsync(Guid clubId, StartReconciliationRunRequest request, HttpContext context, IAntiforgery antiforgery,
        TenantContext tenant, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (tenant.HasTenant) return Results.Forbid();
        if (request.DisciplineId is { } d) tenant.SetDiscipline(clubId, d); else tenant.SetClub(clubId);
        return await StartAsync(clubId, request.DisciplineId, request, context, ct);
    }

    private static async Task<IResult> StartAsync(Guid clubId, Guid? disciplineId, StartReconciliationRunRequest request, HttpContext context, CancellationToken ct)
    {
        if (context.RequestServices.GetService<ReconciliationService>() is not { } service) return Unavailable();
        var outcome = await service.RunManualAsync(clubId, disciplineId, new RunRequest(request.Mode, request.From, request.To, request.Operation), Actor(context), ct);
        return outcome.Failure switch
        {
            RunFailure.None => Results.Created("/api/reconciliation/runs", outcome.Runs.Select(ToResponse).ToList()),
            RunFailure.InvalidMode => Invalid("mode", "Elegí pendientes, rango de fechas u operación."),
            RunFailure.InvalidRange => Invalid("range", $"El rango debe tener inicio y fin, y abarcar hasta {ReconciliationService.MaxRangeDays} días."),
            RunFailure.OperationRequired => Invalid("operation", "Indicá la operación a conciliar."),
            RunFailure.OperationOutOfScope => Results.NotFound(new { code = "operation_out_of_scope" }),
            RunFailure.InProgress => Results.Conflict(new { code = "reconciliation_in_progress" }),
            _ => Results.StatusCode(500),
        };
    }

    private static async Task<IResult> ChangeAsync(HttpContext context, IAntiforgery antiforgery, TenantContext tenant,
        Func<ReconciliationService, Guid, Guid, ReconciliationActor, Task<DifferenceOutcome>> change, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        // SPEC-009: el administrador investiga y resuelve sólo diferencias de su disciplina; el delegado no resuelve (AC-009-10).
        if (tenant.DisciplineId is not { } disciplineId || !context.User.IsInRole("DisciplineAdministrator")) return Results.Forbid();
        if (context.RequestServices.GetService<ReconciliationService>() is not { } service) return Unavailable();
        return Map(await change(service, tenant.ClubId, disciplineId, Actor(context)), created: false);
    }

    private static async Task<IResult> ReopenAsync(Guid clubId, Guid id, ReopenDifferenceRequest request, HttpContext context, IAntiforgery antiforgery,
        TenantContext tenant, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (tenant.HasTenant) return Results.Forbid();
        if (context.RequestServices.GetService<ReconciliationService>() is not { } service) return Unavailable();
        return Map(await service.ReopenAsync(clubId, id, request.Reason, Actor(context), ct), created: true);
    }

    private static IResult Map(DifferenceOutcome outcome, bool created) => outcome.Failure switch
    {
        DifferenceFailure.None => created
            ? Results.Created($"/api/reconciliation/differences/{outcome.Difference!.Id}", ToResponse(outcome.Difference))
            : Results.Ok(ToResponse(outcome.Difference!)),
        DifferenceFailure.NotFound => Results.NotFound(),
        DifferenceFailure.InvalidTransition => Results.Conflict(new { code = "invalid_difference_transition" }),
        DifferenceFailure.AlreadyReopened => Results.Conflict(new { code = "difference_already_reopened" }),
        DifferenceFailure.OpenDifferenceExists => Results.Conflict(new { code = "open_difference_exists" }),
        DifferenceFailure.TypeRequired => Invalid("resolutionTypeId", "Elegí un tipo de resolución."),
        DifferenceFailure.TypeInactive => Invalid("resolutionTypeId", "El tipo de resolución no está activo."),
        DifferenceFailure.ReasonRequired => Invalid("reason", "Explicá el motivo."),
        _ => Results.StatusCode(500),
    };

    private static async Task<IResult> SaveTypeAsync(Guid? id, SaveResolutionTypeRequest request, HttpContext context, IAntiforgery antiforgery, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (context.RequestServices.GetService<ReconciliationService>() is not { } service) return Unavailable();
        var name = (request.Name ?? string.Empty).Trim(); var description = (request.Description ?? string.Empty).Trim();
        var errors = new Dictionary<string, string[]>();
        if (name.Length is < 3 or > 100) errors["name"] = ["Entre 3 y 100 caracteres."];
        if (description.Length is < 3 or > 500) errors["description"] = ["Entre 3 y 500 caracteres."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        try
        {
            var saved = await service.SaveResolutionTypeAsync(id, name, description, request.IsActive, Actor(context), ct);
            if (saved is null) return Results.NotFound();
            return id is null ? Results.Created($"/api/admin/reconciliation/resolution-types/{saved.Id}", ToResponse(saved)) : Results.Ok(ToResponse(saved));
        }
        catch (DbUpdateException exception) when (exception.InnerException is Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation })
        {
            return Results.Conflict(new { code = "resolution_type_name_taken" });
        }
    }

    private static async Task<IResult> SettingsAsync(HttpContext context, CancellationToken ct)
    {
        if (context.RequestServices.GetService<ReconciliationService>() is not { } service) return Unavailable();
        return Results.Ok(await StatusAsync(service, ct));
    }

    private static async Task<IResult> SetSettingsAsync(SetReconciliationSettingRequest request, HttpContext context, IAntiforgery antiforgery, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (context.RequestServices.GetService<ReconciliationService>() is not { } service) return Unavailable();
        var errors = new Dictionary<string, string[]>();
        if (!ReconciliationSetting.AllowedIntervals.Contains(request.IntervalHours)) errors["intervalHours"] = ["Cada 6, 12 o 24 horas desde las 06:00."];
        if (request.AlertDays is < ReconciliationSetting.MinAlertDays or > ReconciliationSetting.MaxAlertDays)
            errors["alertDays"] = [$"Entre {ReconciliationSetting.MinAlertDays} y {ReconciliationSetting.MaxAlertDays} días."];
        if ((request.Reason ?? string.Empty).Trim().Length is < 3 or > 500) errors["reason"] = ["Indicá el motivo (3 a 500 caracteres)."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        await service.SetSettingAsync(request.IntervalHours, request.AlertDays, request.Reason, Actor(context), ct);
        return Results.Ok(await StatusAsync(service, ct));
    }

    private static async Task<ReconciliationSettingsStatusResponse> StatusAsync(ReconciliationService service, CancellationToken ct)
    {
        static ReconciliationSettingResponse Map(ReconciliationSetting x) => new(x.IntervalHours, x.AlertDays, x.ChangedBy, x.ChangedAt, x.Reason);
        return new(Map(await service.SettingAsync(ct)), (await service.SettingHistoryAsync(ct)).Select(Map).ToList(), ReconciliationSetting.AllowedIntervals,
            ReconciliationSetting.MinAlertDays, ReconciliationSetting.MaxAlertDays);
    }

    private static async Task<IResult> ResolveIncidentAsync(Guid clubId, Guid incidentId, ResolveIncidentRequest request, HttpContext context,
        IAntiforgery antiforgery, IncidentService incidents, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        var note = (request.Note ?? string.Empty).Trim();
        if (note.Length is < 3 or > 500) return Invalid("note", "Indicá cómo se resolvió (3 a 500 caracteres).");
        var resolved = await incidents.ResolveByIdAsync(clubId, incidentId, context.User.FindFirstValue(ClaimTypes.NameIdentifier)!, note, ct);
        return resolved is null ? Results.NotFound() : Results.NoContent();
    }

    private static async Task<IResult> ListNoticesAsync(bool? activeOnly, HttpContext context, TenantContext tenant, IncidentService incidents,
        AccessDbContext access, CancellationToken ct)
    {
        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var recipient)) return Results.Forbid();
        var clubs = tenant.HasTenant ? [tenant.ClubId] : context.User.IsInRole("Superadministrator")
            ? await access.Clubs.AsNoTracking().IgnoreQueryFilters().Select(x => x.Id).ToListAsync(ct) : [];
        var list = new List<InternalNotificationResponse>();
        foreach (var clubId in clubs)
            list.AddRange((await incidents.ListAsync(clubId, recipient, activeOnly ?? false, ct)).Select(x => new InternalNotificationResponse(x.Notice.Id,
                x.Notice.ClubId, x.Notice.DisciplineId, x.Notice.IncidentId, x.Notice.Type, x.Notice.Title, x.Notice.Detail, x.Notice.CreatedAt,
                x.Notice.UpdatedAt, x.Notice.ReadAt, x.Notice.ResolvedAt, x.Incident.Status, x.Incident.Occurrences, x.Incident.ResolutionSource)));
        return Results.Ok(list.OrderByDescending(x => x.UpdatedAt).ToList());
    }

    private static async Task<IResult> ReadNoticeAsync(Guid id, Guid? clubId, HttpContext context, IAntiforgery antiforgery, TenantContext tenant,
        IncidentService incidents, CancellationToken ct)
    {
        if (!await GuardianPortalEndpoints.HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (!Guid.TryParse(context.User.FindFirstValue(ClaimTypes.NameIdentifier), out var recipient)) return Results.Forbid();
        var club = tenant.HasTenant ? tenant.ClubId : clubId;
        if (club is not { } scope) return Invalid("clubId", "Indicá el club de la notificación.");
        return await incidents.MarkReadAsync(scope, recipient, id, ct) ? Results.NoContent() : Results.NotFound();
    }

    private static ReconciliationActor Actor(HttpContext context) => new(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        context.User.FindFirstValue(ClaimTypes.Role) ?? "unknown", context.TraceIdentifier);

    private static IResult Invalid(string field, string message) => Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    private static IResult Unavailable() => Results.Json(new { code = "online_payments_unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable);

    private static OnlineSettlementResponse ToResponse(Settlement x) => new(x.Id, x.DisciplineId, x.CheckoutId, x.PaymentId, x.Provider, x.ExternalReference,
        x.ProviderPaymentId, x.Recipient, x.ApprovedAt, x.PaidOn, x.ExpectedGross, x.ExpectedPlatformFee, x.FeesAmount, x.Currency, x.Status, x.SettledGross,
        x.GatewayFee, x.PlatformFee, x.NetAmount, x.ExpectedReleaseAt, x.SettledAt, x.LastCheckedAt, x.LastError);

    private static ReconciliationDifferenceResponse ToResponse(ReconciliationDifference x) => new(x.Id, x.ClubId, x.DisciplineId, x.Provider, x.Kind,
        x.CheckoutId, x.PaymentId, x.OperationReference, x.Recipient, x.ExpectedAmount, x.SettledAmount, x.DifferenceAmount, x.Detail, x.Status, x.DetectedAt,
        x.LastSeenAt, x.ClearedAt, x.AlertedAt, x.ReviewStartedBy, x.ReviewStartedAt, x.ResolutionTypeId, x.ResolutionTypeName, x.ResolutionTypeDescription,
        x.ResolutionReason, x.ResolvedBy, x.ResolvedAt, x.ReopenedFromId, x.ReopenReason, x.ReopenedById);

    private static ReconciliationRunResponse ToResponse(ReconciliationRun x) => new(x.Id, x.DisciplineId, x.Provider, x.Trigger, x.ScheduledFor, x.Mode,
        x.From, x.To, x.Operation, x.RequestedBy, x.RequestedRole, x.StartedAt, x.FinishedAt, x.Result, x.Processed, x.Settled, x.Pending, x.Missing,
        x.Reversed, x.Errors, x.DifferencesCreated, x.DifferencesUpdated, x.ErrorSummary);

    private static ReconciliationRunItemResponse ToResponse(ReconciliationRunItem x) => new(x.CheckoutId, x.Outcome, x.Detail, x.CheckedAt);

    private static ResolutionTypeResponse ToResponse(ResolutionType x) => new(x.Id, x.Name, x.Description, x.IsActive, x.UpdatedAt);
}
