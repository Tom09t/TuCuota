using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Sports.Auditing;
using TuCuota.Modules.Sports.Persistence;
using TuCuota.Modules.Sports.Registry;

namespace TuCuota.Api.Sports;

public static class OccasionalParticipationEndpoints
{
    public static void MapOccasionalParticipationEndpoints(this WebApplication app)
    {
        app.MapGet("/api/sports/occasional-participations", async (Guid? enrollmentId, HttpContext context,
            SportsDbContext sports, TenantContext tenant, CancellationToken ct) =>
        {
            if (context.User.FindFirstValue("identity_type") != "tenant" || !tenant.HasTenant) return Results.Forbid();
            return await List(sports, tenant.ClubId, tenant.DisciplineId, enrollmentId, false, ct);
        }).RequireAuthorization("ClubAdministrator").WithName("ListOccasionalParticipations")
            .Produces<List<OccasionalParticipationResponse>>().Produces(403);

        app.MapPost("/api/sports/enrollments/{enrollmentId:guid}/occasional-participations",
            async (Guid enrollmentId, CreateOccasionalParticipationRequest request, HttpContext context,
                IAntiforgery antiforgery, SportsDbContext sports, TenantContext tenant, CancellationToken ct) =>
            {
                if (context.User.FindFirstValue("identity_type") != "tenant" || !tenant.HasTenant || tenant.DisciplineId is null) return Results.Forbid();
                return await Create(enrollmentId, request, context, antiforgery, sports, tenant.ClubId, tenant.DisciplineId.Value, false, ct);
            }).RequireAuthorization("DisciplineAdministrator").WithName("CreateOccasionalParticipation")
            .Produces<OccasionalParticipationResponse>(201).Produces(400).Produces(403).Produces(404).Produces(409);

        app.MapGet("/api/clubs/{clubId:guid}/disciplines/{disciplineId:guid}/sports/occasional-participations",
            async (Guid clubId, Guid disciplineId, Guid? enrollmentId, AccessDbContext access, SportsDbContext sports, CancellationToken ct) =>
            {
                if (!await ScopeExists(access, clubId, disciplineId, ct)) return Results.NotFound();
                return await List(sports, clubId, disciplineId, enrollmentId, true, ct);
            }).RequireAuthorization("Superadministrator").WithName("ListOccasionalParticipationsAsSuperadministrator")
            .Produces<List<OccasionalParticipationResponse>>().Produces(404);

        app.MapPost("/api/clubs/{clubId:guid}/disciplines/{disciplineId:guid}/sports/enrollments/{enrollmentId:guid}/occasional-participations",
            async (Guid clubId, Guid disciplineId, Guid enrollmentId, CreateOccasionalParticipationRequest request,
                HttpContext context, IAntiforgery antiforgery, AccessDbContext access, SportsDbContext sports, CancellationToken ct) =>
            {
                if (!await ScopeExists(access, clubId, disciplineId, ct)) return Results.NotFound();
                return await Create(enrollmentId, request, context, antiforgery, sports, clubId, disciplineId, true, ct);
            }).RequireAuthorization("Superadministrator").WithName("CreateOccasionalParticipationAsSuperadministrator")
            .Produces<OccasionalParticipationResponse>(201).Produces(400).Produces(404).Produces(409);
    }

    private static async Task<IResult> List(SportsDbContext sports, Guid clubId, Guid? disciplineId,
        Guid? enrollmentId, bool global, CancellationToken ct)
    {
        await Begin(sports, clubId, disciplineId, ct);
        var participations = global ? sports.OccasionalParticipations.IgnoreQueryFilters() : sports.OccasionalParticipations;
        var categories = global ? sports.Categories.IgnoreQueryFilters() : sports.Categories;
        var query = from participation in participations
                    join category in categories on new { participation.ClubId, participation.DisciplineId, participation.CategoryId }
                        equals new { category.ClubId, category.DisciplineId, CategoryId = category.Id }
                    where participation.ClubId == clubId && (disciplineId == null || participation.DisciplineId == disciplineId)
                        && (enrollmentId == null || participation.EnrollmentId == enrollmentId)
                    orderby participation.ParticipationDate descending, participation.CreatedAt descending
                    select new OccasionalParticipationResponse(participation.Id, participation.EnrollmentId,
                        participation.CategoryId, category.Name, participation.ParticipationDate, participation.CreatedAt);
        var result = await query.ToListAsync(ct); await sports.Database.CommitTransactionAsync(ct); return Results.Ok(result);
    }

    private static async Task<IResult> Create(Guid enrollmentId, CreateOccasionalParticipationRequest request,
        HttpContext context, IAntiforgery antiforgery, SportsDbContext sports, Guid clubId, Guid disciplineId,
        bool global, CancellationToken ct)
    {
        try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
        await Begin(sports, clubId, disciplineId, ct);
        var enrollments = global ? sports.Enrollments.IgnoreQueryFilters() : sports.Enrollments;
        var categories = global ? sports.Categories.IgnoreQueryFilters() : sports.Categories;
        var enrollment = await enrollments.SingleOrDefaultAsync(x => x.Id == enrollmentId && x.ClubId == clubId && x.DisciplineId == disciplineId && x.IsActive, ct);
        var category = await categories.SingleOrDefaultAsync(x => x.Id == request.CategoryId && x.ClubId == clubId && x.DisciplineId == disciplineId && x.IsActive, ct);
        if (enrollment is null || category is null) { await sports.Database.RollbackTransactionAsync(ct); return Results.NotFound(); }
        if (enrollment.CategoryId == category.Id) { await sports.Database.RollbackTransactionAsync(ct); return Results.Conflict(new { code = "category_is_enrollment_category" }); }
        var now = DateTimeOffset.UtcNow; var participation = new OccasionalParticipation { Id = Guid.NewGuid(), ClubId = clubId,
            DisciplineId = disciplineId, EnrollmentId = enrollmentId, CategoryId = category.Id,
            ParticipationDate = request.ParticipationDate, CreatedAt = now };
        sports.OccasionalParticipations.Add(participation); sports.AuditEvents.Add(new SportsAuditEvent
        {
            AuditId = Guid.NewGuid(), OccurredAt = now, ClubId = clubId, DisciplineId = disciplineId,
            ActorId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!, ActorType = context.User.FindFirstValue(ClaimTypes.Role)!,
            SessionId = context.User.FindFirstValue("session_id"), Action = "occasional-participation.created",
            ResourceType = "OccasionalParticipation", ResourceId = participation.Id.ToString(), Result = "succeeded",
            NewValues = JsonSerializer.Serialize(new { enrollmentId, CategoryId = category.Id, request.ParticipationDate }),
            CorrelationId = context.TraceIdentifier, SchemaVersion = 1
        });
        await sports.SaveChangesAsync(ct); await sports.Database.CommitTransactionAsync(ct);
        return Results.Created($"/api/sports/occasional-participations/{participation.Id}",
            new OccasionalParticipationResponse(participation.Id, enrollmentId, category.Id, category.Name, request.ParticipationDate, now));
    }

    private static Task<bool> ScopeExists(AccessDbContext access, Guid clubId, Guid disciplineId, CancellationToken ct) =>
        access.Disciplines.IgnoreQueryFilters().AnyAsync(x => x.ClubId == clubId && x.Id == disciplineId && x.IsActive, ct);
    private static async Task Begin(SportsDbContext sports, Guid clubId, Guid? disciplineId, CancellationToken ct)
    {
        await sports.Database.BeginTransactionAsync(ct);
        await sports.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
        await sports.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {(disciplineId?.ToString() ?? string.Empty)}, true)", ct);
    }
}
