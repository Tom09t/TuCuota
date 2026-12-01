using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Sports.Auditing;
using TuCuota.Modules.Sports.Persistence;
using TuCuota.Modules.Sports.Registry;

namespace TuCuota.Api.Sports;

public static class SportsLifecycleEndpoints
{
    public static void MapSportsLifecycleEndpoints(this WebApplication app)
    {
        app.MapPut("/api/sports/categories/{categoryId:guid}", (Guid categoryId, UpdateSportsCategoryRequest request,
            HttpContext context, IAntiforgery antiforgery, SportsDbContext sports, TenantContext tenant, CancellationToken ct) =>
            UpdateCategory(categoryId, request, context, antiforgery, sports, tenant, ct))
            .RequireAuthorization("DisciplineAdministrator").WithName("UpdateSportsCategory");
        app.MapPut("/api/sports/categories/{categoryId:guid}/status", (Guid categoryId, UpdateSportsCategoryStatusRequest request,
            HttpContext context, IAntiforgery antiforgery, SportsDbContext sports, TenantContext tenant, CancellationToken ct) =>
            UpdateCategoryStatus(categoryId, request, context, antiforgery, sports, tenant, ct))
            .RequireAuthorization("DisciplineAdministrator").WithName("UpdateSportsCategoryStatus");
        app.MapPut("/api/sports/profiles/{profileId:guid}", (Guid profileId, UpdatePlayerProfileRequest request,
            HttpContext context, IAntiforgery antiforgery, SportsDbContext sports, TenantContext tenant, CancellationToken ct) =>
            UpdateProfile(profileId, request, context, antiforgery, sports, tenant, ct))
            .RequireAuthorization("DisciplineAdministrator").WithName("UpdatePlayerProfile");
        app.MapPut("/api/sports/enrollments/{enrollmentId:guid}/status", (Guid enrollmentId, UpdateEnrollmentStatusRequest request,
            HttpContext context, IAntiforgery antiforgery, SportsDbContext sports, TenantContext tenant, CancellationToken ct) =>
            UpdateEnrollmentStatus(enrollmentId, request, context, antiforgery, sports, tenant, ct))
            .RequireAuthorization("DisciplineAdministrator").WithName("UpdatePlayerEnrollmentStatus");
        app.MapPut("/api/sports/enrollments/{enrollmentId:guid}/category", (Guid enrollmentId, ChangeEnrollmentCategoryRequest request,
            HttpContext context, IAntiforgery antiforgery, SportsDbContext sports, TenantContext tenant, CancellationToken ct) =>
            ChangeCategory(enrollmentId, request, context, antiforgery, sports, tenant, ct))
            .RequireAuthorization("DisciplineAdministrator").WithName("ChangePlayerEnrollmentCategory");
        app.MapGet("/api/sports/enrollments/{enrollmentId:guid}/category-history", async (Guid enrollmentId,
            SportsDbContext sports, TenantContext tenant, CancellationToken ct) =>
        {
            if (!tenant.HasTenant || tenant.DisciplineId is null) return Results.Forbid();
            await Begin(sports, tenant, ct);
            if (!await sports.Enrollments.AnyAsync(x => x.Id == enrollmentId, ct)) { await sports.Database.RollbackTransactionAsync(ct); return Results.NotFound(); }
            var result = await sports.CategoryChanges.Where(x => x.EnrollmentId == enrollmentId).OrderBy(x => x.ChangedAt)
                .Select(x => new CategoryChangeResponse(x.Id, x.EnrollmentId, x.PreviousCategoryId, x.NewCategoryId, x.ChangedAt)).ToListAsync(ct);
            await sports.Database.CommitTransactionAsync(ct); return Results.Ok(result);
        }).RequireAuthorization("ClubAdministrator").WithName("ListPlayerEnrollmentCategoryHistory");
    }

    private static async Task<IResult> UpdateCategory(Guid id, UpdateSportsCategoryRequest request, HttpContext context,
        IAntiforgery antiforgery, SportsDbContext sports, TenantContext tenant, CancellationToken ct)
    {
        if (!await Validate(antiforgery, context) || !ValidScope(tenant)) return Results.Forbid();
        var name = request.Name.Trim(); if (name.Length is < 1 or > 200) return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["El nombre es obligatorio y admite hasta 200 caracteres."] });
        await Begin(sports, tenant, ct); var item = await sports.Categories.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) { await sports.Database.RollbackTransactionAsync(ct); return Results.NotFound(); }
        item.Name = name; item.UpdatedAt = DateTimeOffset.UtcNow; Audit(sports, context, tenant, "category.updated", "SportsCategory", id, new { item.Name });
        await Save(sports, ct); return Results.Ok(new SportsCategoryResponse(item.Id, item.ClubId, item.DisciplineId, item.Name, item.IsActive, item.CreatedAt, item.UpdatedAt));
    }

    private static async Task<IResult> UpdateCategoryStatus(Guid id, UpdateSportsCategoryStatusRequest request, HttpContext context,
        IAntiforgery antiforgery, SportsDbContext sports, TenantContext tenant, CancellationToken ct)
    {
        if (!await Validate(antiforgery, context) || !ValidScope(tenant)) return Results.Forbid();
        await Begin(sports, tenant, ct); var item = await sports.Categories.SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null) { await sports.Database.RollbackTransactionAsync(ct); return Results.NotFound(); }
        item.IsActive = request.IsActive; item.UpdatedAt = DateTimeOffset.UtcNow; Audit(sports, context, tenant, request.IsActive ? "category.reactivated" : "category.inactivated", "SportsCategory", id, new { item.IsActive });
        await Save(sports, ct); return Results.Ok(new SportsCategoryResponse(item.Id, item.ClubId, item.DisciplineId, item.Name, item.IsActive, item.CreatedAt, item.UpdatedAt));
    }

    private static async Task<IResult> UpdateProfile(Guid id, UpdatePlayerProfileRequest request, HttpContext context,
        IAntiforgery antiforgery, SportsDbContext sports, TenantContext tenant, CancellationToken ct)
    {
        if (!await Validate(antiforgery, context) || !ValidScope(tenant)) return Results.Forbid();
        var first = request.FirstName.Trim(); var last = request.LastName.Trim();
        if (first.Length is < 1 or > 200 || last.Length is < 1 or > 200 || request.Phone?.Length > 100 || request.Email?.Length > 320 || request.GuardianName?.Length > 200) return Results.ValidationProblem(new Dictionary<string, string[]> { ["profile"] = ["Los datos de la ficha no son válidos."] });
        await Begin(sports, tenant, ct);
        if (!await sports.Enrollments.AnyAsync(x => x.ProfileId == id, ct)) { await sports.Database.RollbackTransactionAsync(ct); return Results.NotFound(); }
        var item = await sports.PlayerProfiles.SingleAsync(x => x.Id == id, ct); item.FirstName = first; item.LastName = last;
        item.BirthDate = request.BirthDate; item.Phone = Clean(request.Phone); item.Email = Clean(request.Email); item.GuardianName = Clean(request.GuardianName); item.UpdatedAt = DateTimeOffset.UtcNow;
        Audit(sports, context, tenant, "player-profile.updated", "ClubPlayerProfile", id, new { item.FirstName, item.LastName }); await Save(sports, ct); return Results.NoContent();
    }

    private static async Task<IResult> UpdateEnrollmentStatus(Guid id, UpdateEnrollmentStatusRequest request, HttpContext context,
        IAntiforgery antiforgery, SportsDbContext sports, TenantContext tenant, CancellationToken ct)
    {
        if (!await Validate(antiforgery, context) || !ValidScope(tenant)) return Results.Forbid(); await Begin(sports, tenant, ct);
        var item = await sports.Enrollments.SingleOrDefaultAsync(x => x.Id == id, ct); if (item is null) { await sports.Database.RollbackTransactionAsync(ct); return Results.NotFound(); }
        var now = DateTimeOffset.UtcNow; item.IsActive = request.IsActive; item.InactivatedAt = request.IsActive ? null : now; item.UpdatedAt = now;
        Audit(sports, context, tenant, request.IsActive ? "enrollment.reactivated" : "enrollment.inactivated", "Enrollment", id, new { item.IsActive, item.InactivatedAt }); await Save(sports, ct); return Results.NoContent();
    }

    private static async Task<IResult> ChangeCategory(Guid id, ChangeEnrollmentCategoryRequest request, HttpContext context,
        IAntiforgery antiforgery, SportsDbContext sports, TenantContext tenant, CancellationToken ct)
    {
        if (!await Validate(antiforgery, context) || !ValidScope(tenant)) return Results.Forbid(); await Begin(sports, tenant, ct);
        var item = await sports.Enrollments.SingleOrDefaultAsync(x => x.Id == id, ct); var category = await sports.Categories.SingleOrDefaultAsync(x => x.Id == request.CategoryId && x.IsActive, ct);
        if (item is null || category is null) { await sports.Database.RollbackTransactionAsync(ct); return Results.NotFound(); }
        if (item.CategoryId == category.Id) { await sports.Database.RollbackTransactionAsync(ct); return Results.Conflict(new { code = "category_unchanged" }); }
        var previous = item.CategoryId; var now = DateTimeOffset.UtcNow; item.CategoryId = category.Id; item.UpdatedAt = now;
        sports.CategoryChanges.Add(new CategoryChange { Id = Guid.NewGuid(), ClubId = item.ClubId, DisciplineId = item.DisciplineId, EnrollmentId = item.Id, PreviousCategoryId = previous, NewCategoryId = category.Id, ChangedAt = now });
        Audit(sports, context, tenant, "enrollment.category-changed", "Enrollment", id, new { PreviousCategoryId = previous, NewCategoryId = category.Id }); await Save(sports, ct); return Results.NoContent();
    }

    private static bool ValidScope(TenantContext tenant) => tenant.HasTenant && tenant.DisciplineId is not null;
    private static async Task Begin(SportsDbContext db, TenantContext tenant, CancellationToken ct) { await db.Database.BeginTransactionAsync(ct); await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {tenant.ClubId.ToString()}, true)", ct); await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {tenant.DisciplineId!.Value.ToString()}, true)", ct); }
    private static async Task Save(SportsDbContext db, CancellationToken ct) { await db.SaveChangesAsync(ct); await db.Database.CommitTransactionAsync(ct); }
    private static async Task<bool> Validate(IAntiforgery antiforgery, HttpContext context) { try { await antiforgery.ValidateRequestAsync(context); return true; } catch (AntiforgeryValidationException) { return false; } }
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static void Audit(SportsDbContext db, HttpContext context, TenantContext tenant, string action, string type, Guid id, object values) => db.AuditEvents.Add(new SportsAuditEvent { AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow, ClubId = tenant.ClubId, DisciplineId = tenant.DisciplineId!.Value, ActorId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!, ActorType = context.User.FindFirstValue(ClaimTypes.Role)!, SessionId = context.User.FindFirstValue("session_id"), Action = action, ResourceType = type, ResourceId = id.ToString(), Result = "succeeded", NewValues = JsonSerializer.Serialize(values), CorrelationId = context.TraceIdentifier, SchemaVersion = 1 });
}
