using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Sports.Auditing;
using TuCuota.Modules.Sports.Guardians;
using TuCuota.Modules.Sports.Persistence;
using TuCuota.Modules.Sports.Registry;

namespace TuCuota.Api.Sports;

public static class SportsEndpoints
{
    public static void MapSportsEndpoints(this WebApplication app)
    {
        app.MapSportsLifecycleEndpoints();
        app.MapSportsImportEndpoints();
        app.MapGet("/api/sports/categories", async (HttpContext context, SportsDbContext sports, TenantContext tenant,
            CancellationToken cancellationToken) =>
        {
            if (!TryTenantScope(context, tenant, false, out _, out _)) return Results.Forbid();
            await BeginSportsScopeAsync(sports, tenant.ClubId, tenant.DisciplineId, cancellationToken);
            var result = await sports.Categories.AsNoTracking().OrderBy(item => item.Name)
                .Select(item => new SportsCategoryResponse(item.Id, item.ClubId, item.DisciplineId, item.Name,
                    item.IsActive, item.CreatedAt, item.UpdatedAt)).ToListAsync(cancellationToken);
            await sports.Database.CommitTransactionAsync(cancellationToken);
            return Results.Ok(result);
        }).RequireAuthorization("ClubAdministrator").WithName("ListSportsCategories")
            .Produces<List<SportsCategoryResponse>>().Produces(403);

        app.MapPost("/api/sports/categories", async (CreateSportsCategoryRequest request, HttpContext context,
            IAntiforgery antiforgery, AccessDbContext access, SportsDbContext sports, TenantContext tenant,
            CancellationToken cancellationToken) =>
        {
            if (!TryTenantScope(context, tenant, true, out var clubId, out var disciplineId)) return Results.Forbid();
            return await CreateCategoryAsync(request, context, antiforgery, access, sports, clubId, disciplineId,
                cancellationToken);
        }).RequireAuthorization("DisciplineAdministrator").WithName("CreateSportsCategory")
            .Produces<SportsCategoryResponse>(201).ProducesValidationProblem().Produces(400).Produces(403).Produces(409);

        app.MapGet("/api/sports/enrollments", async (HttpContext context, SportsDbContext sports, TenantContext tenant,
            CancellationToken cancellationToken) =>
        {
            if (!TryTenantScope(context, tenant, false, out _, out _)) return Results.Forbid();
            await BeginSportsScopeAsync(sports, tenant.ClubId, tenant.DisciplineId, cancellationToken);
            var result = await EnrollmentQuery(sports).ToListAsync(cancellationToken);
            result = [.. result.OrderBy(item => item.LastName).ThenBy(item => item.FirstName)];
            await sports.Database.CommitTransactionAsync(cancellationToken);
            return Results.Ok(result);
        }).RequireAuthorization("ClubAdministrator").WithName("ListPlayerEnrollments")
            .Produces<List<PlayerEnrollmentResponse>>().Produces(403);

        app.MapPost("/api/sports/enrollments", async (CreatePlayerEnrollmentRequest request, HttpContext context,
            IAntiforgery antiforgery, AccessDbContext access, SportsDbContext sports, TenantContext tenant,
            CancellationToken cancellationToken) =>
        {
            if (!TryTenantScope(context, tenant, true, out var clubId, out var disciplineId)) return Results.Forbid();
            return await CreateEnrollmentAsync(request, context, antiforgery, access, sports, clubId, disciplineId,
                cancellationToken);
        }).RequireAuthorization("DisciplineAdministrator").WithName("CreatePlayerEnrollment")
            .Produces<PlayerEnrollmentResponse>(201).ProducesValidationProblem().Produces(400).Produces(403).Produces(404).Produces(409);

        app.MapGet("/api/clubs/{clubId:guid}/disciplines/{disciplineId:guid}/sports/categories",
            async (Guid clubId, Guid disciplineId, AccessDbContext access, SportsDbContext sports, CancellationToken cancellationToken) =>
            {
                if (!await ScopeExistsAsync(access, clubId, disciplineId, true, cancellationToken)) return Results.NotFound();
                await BeginSportsScopeAsync(sports, clubId, disciplineId, cancellationToken);
                var result = await sports.Categories.IgnoreQueryFilters().Where(item => item.ClubId == clubId && item.DisciplineId == disciplineId)
                    .OrderBy(item => item.Name).Select(item => new SportsCategoryResponse(item.Id, item.ClubId, item.DisciplineId,
                        item.Name, item.IsActive, item.CreatedAt, item.UpdatedAt)).ToListAsync(cancellationToken);
                await sports.Database.CommitTransactionAsync(cancellationToken); return Results.Ok(result);
            }).RequireAuthorization("Superadministrator").WithName("ListSportsCategoriesAsSuperadministrator")
            .Produces<List<SportsCategoryResponse>>().Produces(404);

        app.MapPost("/api/clubs/{clubId:guid}/disciplines/{disciplineId:guid}/sports/categories",
            async (Guid clubId, Guid disciplineId, CreateSportsCategoryRequest request, HttpContext context,
                IAntiforgery antiforgery, AccessDbContext access, SportsDbContext sports, CancellationToken cancellationToken) =>
                await CreateCategoryAsync(request, context, antiforgery, access, sports, clubId, disciplineId, cancellationToken, true))
            .RequireAuthorization("Superadministrator").WithName("CreateSportsCategoryAsSuperadministrator")
            .Produces<SportsCategoryResponse>(201).ProducesValidationProblem().Produces(400).Produces(404).Produces(409);

        app.MapGet("/api/clubs/{clubId:guid}/disciplines/{disciplineId:guid}/sports/enrollments",
            async (Guid clubId, Guid disciplineId, AccessDbContext access, SportsDbContext sports, CancellationToken cancellationToken) =>
            {
                if (!await ScopeExistsAsync(access, clubId, disciplineId, true, cancellationToken)) return Results.NotFound();
                await BeginSportsScopeAsync(sports, clubId, disciplineId, cancellationToken);
                var result = await EnrollmentQuery(sports, true).Where(item => item.ClubId == clubId && item.DisciplineId == disciplineId)
                    .ToListAsync(cancellationToken);
                result = [.. result.OrderBy(item => item.LastName).ThenBy(item => item.FirstName)];
                await sports.Database.CommitTransactionAsync(cancellationToken); return Results.Ok(result);
            }).RequireAuthorization("Superadministrator").WithName("ListPlayerEnrollmentsAsSuperadministrator")
            .Produces<List<PlayerEnrollmentResponse>>().Produces(404);

        app.MapPost("/api/clubs/{clubId:guid}/disciplines/{disciplineId:guid}/sports/enrollments",
            async (Guid clubId, Guid disciplineId, CreatePlayerEnrollmentRequest request, HttpContext context,
                IAntiforgery antiforgery, AccessDbContext access, SportsDbContext sports, CancellationToken cancellationToken) =>
                await CreateEnrollmentAsync(request, context, antiforgery, access, sports, clubId, disciplineId,
                    cancellationToken, true))
            .RequireAuthorization("Superadministrator").WithName("CreatePlayerEnrollmentAsSuperadministrator")
            .Produces<PlayerEnrollmentResponse>(201).ProducesValidationProblem().Produces(400).Produces(404).Produces(409);
    }

    private static async Task<IResult> CreateCategoryAsync(CreateSportsCategoryRequest request, HttpContext context,
        IAntiforgery antiforgery, AccessDbContext access, SportsDbContext sports, Guid clubId, Guid disciplineId,
        CancellationToken cancellationToken, bool global = false)
    {
        if (!await HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        var name = request.Name.Trim();
        if (name.Length is < 1 or > 200) return Results.ValidationProblem(new Dictionary<string, string[]> { ["name"] = ["El nombre es obligatorio y admite hasta 200 caracteres."] });
        if (!await ScopeExistsAsync(access, clubId, disciplineId, global, cancellationToken)) return Results.NotFound();
        await BeginSportsScopeAsync(sports, clubId, disciplineId, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var category = new SportsCategory { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId,
            Name = name, IsActive = true, CreatedAt = now, UpdatedAt = now };
        sports.Categories.Add(category); sports.AuditEvents.Add(NewAudit(context, clubId, disciplineId,
            "category.created", "SportsCategory", category.Id, new { category.Name, category.IsActive }));
        await sports.SaveChangesAsync(cancellationToken); await sports.Database.CommitTransactionAsync(cancellationToken);
        return Results.Created($"/api/sports/categories/{category.Id}", new SportsCategoryResponse(category.Id,
            clubId, disciplineId, category.Name, category.IsActive, category.CreatedAt, category.UpdatedAt));
    }

    private static async Task<IResult> CreateEnrollmentAsync(CreatePlayerEnrollmentRequest request, HttpContext context,
        IAntiforgery antiforgery, AccessDbContext access, SportsDbContext sports, Guid clubId, Guid disciplineId,
        CancellationToken cancellationToken, bool global = false)
    {
        if (!await HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        var normalizedDni = NormalizeDni(request.Dni); var firstName = request.FirstName.Trim(); var lastName = request.LastName.Trim();
        if (normalizedDni is null || firstName.Length is < 1 or > 200 || lastName.Length is < 1 or > 200)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["player"] = ["DNI, nombre y apellido son obligatorios y deben ser válidos."] });
        if (request.Phone?.Length > 100 || request.Email?.Length > 320 || request.GuardianName?.Length > 200)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["optionalData"] = ["Uno de los datos opcionales supera el límite permitido."] });
        // CON-026: responsables en el alta; sin responsables, el correo del jugador es obligatorio y él queda como contacto del portal.
        var playerEmail = string.IsNullOrWhiteSpace(request.Email) ? null : GuardianLinkEndpoints.NormalizeEmail(request.Email);
        if (!string.IsNullOrWhiteSpace(request.Email) && playerEmail is null)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["email"] = ["El correo del jugador no es válido."] });
        var guardians = new List<(string FullName, string Email)>();
        foreach (var item in request.Guardians ?? [])
        {
            var name = (item.FullName ?? string.Empty).Trim(); var email = GuardianLinkEndpoints.NormalizeEmail(item.Email);
            if (name.Length is < 1 or > 200 || email is null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["guardians"] = ["Cada responsable necesita nombre (hasta 200 caracteres) y un correo válido."] });
            if (guardians.Any(existing => string.Equals(existing.Email, email, StringComparison.OrdinalIgnoreCase)))
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["guardians"] = ["Hay responsables repetidos."] });
            guardians.Add((name, email));
        }
        if (guardians.Count > 5)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["guardians"] = ["Se admiten hasta 5 responsables por jugador."] });
        if (guardians.Count == 0)
        {
            if (playerEmail is null)
                return Results.ValidationProblem(new Dictionary<string, string[]> { ["email"] = ["Si el jugador no tiene responsable, su correo es obligatorio."] });
            guardians.Add(($"{firstName} {lastName}", playerEmail));
        }
        // Jugador, inscripción, identidades y vínculos se confirman juntos en la transacción de Access (el middleware confirma o revierte).
        await GuardianLinkEndpoints.JoinAccessTransactionAsync(access, sports, clubId, disciplineId, cancellationToken);
        if (!await ScopeExistsAsync(access, clubId, disciplineId, global, cancellationToken)) return Results.NotFound();
        var category = await sports.Categories.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.Id == request.CategoryId
            && item.ClubId == clubId && item.DisciplineId == disciplineId && item.IsActive, cancellationToken);
        if (category is null) return Results.NotFound();
        try
        {
            var player = await sports.Players.SingleOrDefaultAsync(item => item.NormalizedDni == normalizedDni, cancellationToken);
            var now = DateTimeOffset.UtcNow;
            if (player is null) { player = new Player { Id = Guid.NewGuid(), NormalizedDni = normalizedDni, CreatedAt = now }; sports.Players.Add(player); }
            var profile = await sports.PlayerProfiles.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.ClubId == clubId && item.PlayerId == player.Id, cancellationToken);
            if (profile is null)
            {
                profile = new ClubPlayerProfile { Id = Guid.NewGuid(), ClubId = clubId, PlayerId = player.Id,
                    FirstName = firstName, LastName = lastName, BirthDate = request.BirthDate, Phone = NullIfBlank(request.Phone),
                    Email = playerEmail, GuardianName = NullIfBlank(request.GuardianName), IsActive = true,
                    CreatedAt = now, UpdatedAt = now };
                sports.PlayerProfiles.Add(profile);
            }
            else if (profile.Email is null && playerEmail is not null) { profile.Email = playerEmail; profile.UpdatedAt = now; }
            // CON-027: volver a inscribir a un jugador eliminado recupera su inscripción (y su historial) en la disciplina.
            var enrollment = await sports.Enrollments.IgnoreQueryFilters().SingleOrDefaultAsync(item => item.ClubId == clubId
                && item.DisciplineId == disciplineId && item.ProfileId == profile.Id && item.DeletedAt != null, cancellationToken);
            if (enrollment is not null)
            {
                if (enrollment.CategoryId != category.Id)
                    sports.CategoryChanges.Add(new CategoryChange { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, EnrollmentId = enrollment.Id,
                        PreviousCategoryId = enrollment.CategoryId, NewCategoryId = category.Id, ChangedAt = now });
                enrollment.CategoryId = category.Id; enrollment.IsActive = true; enrollment.InactivatedAt = null; enrollment.DeletedAt = null;
                enrollment.DeletedBy = null; enrollment.UpdatedAt = now;
                profile.FirstName = firstName; profile.LastName = lastName; profile.UpdatedAt = now;
                sports.AuditEvents.Add(NewAudit(context, clubId, disciplineId, "player-enrollment.restored", "Enrollment", enrollment.Id,
                    new { PlayerId = player.Id, ProfileId = profile.Id, CategoryId = category.Id }));
            }
            else
            {
                enrollment = new Enrollment { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId,
                    ProfileId = profile.Id, CategoryId = category.Id, IsActive = true, CreatedAt = now, UpdatedAt = now };
                sports.Enrollments.Add(enrollment); sports.AuditEvents.Add(NewAudit(context, clubId, disciplineId,
                    "player-enrollment.created", "Enrollment", enrollment.Id,
                    new { PlayerId = player.Id, ProfileId = profile.Id, CategoryId = category.Id }));
            }
            await sports.SaveChangesAsync(cancellationToken);
            foreach (var (fullName, email) in guardians)
            {
                var guardian = await GuardianLinkEndpoints.EnsureGuardianAsync(access, context, clubId, disciplineId, fullName, email, now, cancellationToken);
                var link = new GuardianLink { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, EnrollmentId = enrollment.Id,
                    GuardianId = guardian.Id, CreatedAt = now, CreatedBy = context.User.FindFirstValue(ClaimTypes.NameIdentifier)! };
                sports.GuardianLinks.Add(link); sports.AuditEvents.Add(GuardianLinkEndpoints.LinkAudit(context, clubId, disciplineId, link));
            }
            await sports.SaveChangesAsync(cancellationToken);
            return Results.Created($"/api/sports/enrollments/{enrollment.Id}", new PlayerEnrollmentResponse(enrollment.Id,
                player.Id, profile.Id, clubId, disciplineId, category.Id, category.Name, normalizedDni, profile.FirstName,
                profile.LastName, profile.BirthDate, profile.Phone, profile.Email, profile.GuardianName, true, now));
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Conflict(new { code = "player_or_enrollment_already_exists" });
        }
    }

    private static IQueryable<PlayerEnrollmentResponse> EnrollmentQuery(SportsDbContext sports, bool ignoreFilters = false)
    {
        var enrollments = ignoreFilters ? sports.Enrollments.IgnoreQueryFilters() : sports.Enrollments;
        var profiles = ignoreFilters ? sports.PlayerProfiles.IgnoreQueryFilters() : sports.PlayerProfiles;
        var categories = ignoreFilters ? sports.Categories.IgnoreQueryFilters() : sports.Categories;
        return from enrollment in enrollments
               where enrollment.DeletedAt == null
               join profile in profiles on new { enrollment.ClubId, Id = enrollment.ProfileId } equals new { profile.ClubId, profile.Id }
               join player in sports.Players on profile.PlayerId equals player.Id
               join category in categories on new { enrollment.ClubId, enrollment.DisciplineId, Id = enrollment.CategoryId }
                   equals new { category.ClubId, category.DisciplineId, category.Id }
               select new PlayerEnrollmentResponse(enrollment.Id, player.Id, profile.Id, enrollment.ClubId,
                   enrollment.DisciplineId, category.Id, category.Name, player.NormalizedDni, profile.FirstName,
                   profile.LastName, profile.BirthDate, profile.Phone, profile.Email, profile.GuardianName,
                   enrollment.IsActive, enrollment.CreatedAt);
    }

    private static bool TryTenantScope(HttpContext context, TenantContext tenant, bool requiresDiscipline,
        out Guid clubId, out Guid disciplineId)
    {
        clubId = tenant.ClubId; disciplineId = tenant.DisciplineId ?? Guid.Empty;
        return context.User.FindFirstValue("identity_type") == "tenant" && tenant.HasTenant
            && (!requiresDiscipline || disciplineId != Guid.Empty);
    }

    private static Task<bool> ScopeExistsAsync(AccessDbContext access, Guid clubId, Guid disciplineId, bool global,
        CancellationToken cancellationToken) => (global ? access.Disciplines.IgnoreQueryFilters() : access.Disciplines)
        .AnyAsync(item => item.ClubId == clubId && item.Id == disciplineId && item.IsActive, cancellationToken);

    private static async Task BeginSportsScopeAsync(SportsDbContext sports, Guid clubId, Guid? disciplineId,
        CancellationToken cancellationToken)
    {
        await sports.Database.BeginTransactionAsync(cancellationToken);
        await sports.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", cancellationToken);
        await sports.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {(disciplineId?.ToString() ?? string.Empty)}, true)", cancellationToken);
    }

    private static SportsAuditEvent NewAudit(HttpContext context, Guid clubId, Guid disciplineId, string action,
        string resourceType, Guid resourceId, object values) => new()
    {
        AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow, ClubId = clubId, DisciplineId = disciplineId,
        ActorId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!, ActorType = context.User.FindFirstValue(ClaimTypes.Role)!,
        SessionId = context.User.FindFirstValue("session_id"), Action = action, ResourceType = resourceType,
        ResourceId = resourceId.ToString(), Result = "succeeded", NewValues = JsonSerializer.Serialize(values),
        CorrelationId = context.TraceIdentifier, SchemaVersion = 1,
    };

    private static async Task<bool> HasValidAntiforgeryAsync(IAntiforgery antiforgery, HttpContext context)
    { try { await antiforgery.ValidateRequestAsync(context); return true; } catch (AntiforgeryValidationException) { return false; } }
    private static string? NormalizeDni(string value)
    {
        var normalized = new string(value.Where(character => !char.IsWhiteSpace(character) && character is not '.' and not '-' and not '/').ToArray());
        return normalized.Length is > 0 and <= 32 && normalized.All(char.IsAsciiDigit) ? normalized : null;
    }
    private static string? NullIfBlank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
