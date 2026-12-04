using System.Net.Mail;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Auditing;
using TuCuota.Modules.Access.Guardians;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Sports.Auditing;
using TuCuota.Modules.Sports.Guardians;
using TuCuota.Modules.Sports.Persistence;

namespace TuCuota.Api.Sports;

/// <summary>
/// R5.2 — Vínculos autorizados responsable–jugador (SPEC-016, D2). El administrador de disciplina carga el correo del responsable
/// y crea o revoca el vínculo; el delegado consulta todo el club. La identidad del responsable vive en Access y el vínculo en Sports
/// (ADR-0006); ambos se escriben en la misma transacción (ADR-0010).
/// </summary>
public static class GuardianLinkEndpoints
{
    public static void MapGuardianLinkEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/sports/guardian-links");
        group.MapGet("/", ListAsync).RequireAuthorization("ClubAdministrator").WithName("ListGuardianLinks")
            .Produces<List<GuardianLinkResponse>>().Produces(403);
        group.MapPost("/", CreateAsync).RequireAuthorization("DisciplineAdministrator").WithName("CreateGuardianLink")
            .Produces<GuardianLinkResponse>(201).ProducesValidationProblem().Produces(400).Produces(403).Produces(404).Produces(409);
        group.MapPut("/{linkId:guid}", UpdateAsync).RequireAuthorization("DisciplineAdministrator").WithName("UpdateGuardianLink")
            .Produces<GuardianLinkResponse>().ProducesValidationProblem().Produces(400).Produces(403).Produces(404).Produces(409);
        group.MapPost("/{linkId:guid}/revoke", RevokeAsync).RequireAuthorization("DisciplineAdministrator").WithName("RevokeGuardianLink")
            .Produces<GuardianLinkResponse>().ProducesValidationProblem().Produces(400).Produces(403).Produces(404).Produces(409);
    }

    private static async Task<IResult> ListAsync(Guid? enrollmentId, HttpContext context, AccessDbContext access, SportsDbContext sports,
        TenantContext tenant, CancellationToken ct)
    {
        if (context.User.FindFirstValue("identity_type") != "tenant" || !tenant.HasTenant) return Results.Forbid();
        await BeginSportsScopeAsync(sports, tenant.ClubId, tenant.DisciplineId, ct);
        var rows = await (from link in sports.GuardianLinks
                          join enrollment in sports.Enrollments on new { link.ClubId, link.DisciplineId, Id = link.EnrollmentId }
                              equals new { enrollment.ClubId, enrollment.DisciplineId, enrollment.Id }
                          join profile in sports.PlayerProfiles on new { enrollment.ClubId, Id = enrollment.ProfileId }
                              equals new { profile.ClubId, profile.Id }
                          where (enrollmentId == null || link.EnrollmentId == enrollmentId) && enrollment.DeletedAt == null
                          select new { link, PlayerName = profile.LastName + ", " + profile.FirstName })
            .AsNoTracking().ToListAsync(ct);
        await sports.Database.CommitTransactionAsync(ct);
        var guardianIds = rows.Select(x => x.link.GuardianId).Distinct().ToArray();
        var guardians = await GuardiansAsync(access, tenant.ClubId, guardianIds, ct);
        return Results.Ok(rows.Where(x => guardians.ContainsKey(x.link.GuardianId))
            .OrderBy(x => x.PlayerName).ThenBy(x => x.link.RevokedAt != null).ThenBy(x => x.link.CreatedAt)
            .Select(x => ToResponse(x.link, x.PlayerName, guardians[x.link.GuardianId])).ToList());
    }

    private static async Task<IResult> CreateAsync(CreateGuardianLinkRequest request, HttpContext context, IAntiforgery antiforgery,
        AccessDbContext access, SportsDbContext sports, TenantContext tenant, CancellationToken ct)
    {
        if (!await HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (context.User.FindFirstValue("identity_type") != "tenant" || tenant.DisciplineId is not Guid disciplineId) return Results.Forbid();
        var clubId = tenant.ClubId;
        var fullName = (request.GuardianFullName ?? string.Empty).Trim();
        var email = NormalizeEmail(request.GuardianEmail);
        var errors = new Dictionary<string, string[]>();
        if (fullName.Length is < 1 or > 200) errors["guardianFullName"] = ["El nombre del responsable es obligatorio (hasta 200 caracteres)."];
        if (email is null) errors["guardianEmail"] = ["El correo del responsable no es válido."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        await JoinAccessTransactionAsync(access, sports, clubId, disciplineId, ct);

        var enrollment = await (from item in sports.Enrollments
                                join profile in sports.PlayerProfiles on new { item.ClubId, Id = item.ProfileId } equals new { profile.ClubId, profile.Id }
                                where item.Id == request.EnrollmentId && item.ClubId == clubId && item.DisciplineId == disciplineId && item.DeletedAt == null
                                select new { item.Id, item.IsActive, PlayerName = profile.LastName + ", " + profile.FirstName })
            .AsNoTracking().SingleOrDefaultAsync(ct);
        if (enrollment is null) return Results.NotFound();
        if (!enrollment.IsActive) return Results.Conflict(new { code = "enrollment_inactive" });

        var now = DateTimeOffset.UtcNow;
        var actorId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var guardian = await EnsureGuardianAsync(access, context, clubId, disciplineId, fullName, email!, now, ct);
        if (await sports.GuardianLinks.AnyAsync(x => x.EnrollmentId == enrollment.Id && x.GuardianId == guardian.Id && x.RevokedAt == null, ct))
            return Results.Conflict(new { code = "guardian_link_already_active" });

        var link = new GuardianLink
        {
            Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, EnrollmentId = enrollment.Id, GuardianId = guardian.Id,
            CreatedAt = now, CreatedBy = actorId,
        };
        sports.GuardianLinks.Add(link);
        sports.AuditEvents.Add(SportsAudit(context, clubId, disciplineId, "guardian-link.created", link.Id,
            new { link.EnrollmentId, link.GuardianId }));
        try { await sports.SaveChangesAsync(ct); }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return Results.Conflict(new { code = "guardian_link_already_active" });
        }
        return Results.Created($"/api/sports/guardian-links/{link.Id}", ToResponse(link, enrollment.PlayerName, guardian));
    }

    /// <summary>
    /// CON-027: editar un responsable. Si sólo cambia el nombre se actualiza la identidad; si cambia el correo se revoca el vínculo
    /// y se crea otro con el correo nuevo (no se reescribe el correo de una identidad que puede estar verificada o compartida).
    /// </summary>
    private static async Task<IResult> UpdateAsync(Guid linkId, UpdateGuardianLinkRequest request, HttpContext context, IAntiforgery antiforgery,
        AccessDbContext access, SportsDbContext sports, TenantContext tenant, CancellationToken ct)
    {
        if (!await HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (context.User.FindFirstValue("identity_type") != "tenant" || tenant.DisciplineId is not Guid disciplineId) return Results.Forbid();
        var clubId = tenant.ClubId;
        var fullName = (request.GuardianFullName ?? string.Empty).Trim(); var email = NormalizeEmail(request.GuardianEmail);
        var errors = new Dictionary<string, string[]>();
        if (fullName.Length is < 1 or > 200) errors["guardianFullName"] = ["El nombre del responsable es obligatorio (hasta 200 caracteres)."];
        if (email is null) errors["guardianEmail"] = ["El correo del responsable no es válido."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        await JoinAccessTransactionAsync(access, sports, clubId, disciplineId, ct);
        var row = await (from link in sports.GuardianLinks
                         join enrollment in sports.Enrollments on new { link.ClubId, link.DisciplineId, Id = link.EnrollmentId }
                             equals new { enrollment.ClubId, enrollment.DisciplineId, enrollment.Id }
                         join profile in sports.PlayerProfiles on new { enrollment.ClubId, Id = enrollment.ProfileId } equals new { profile.ClubId, profile.Id }
                         where link.Id == linkId && link.ClubId == clubId && link.DisciplineId == disciplineId && enrollment.DeletedAt == null
                         select new { link, PlayerName = profile.LastName + ", " + profile.FirstName }).SingleOrDefaultAsync(ct);
        if (row is null) return Results.NotFound();
        if (row.link.RevokedAt is not null) return Results.Conflict(new { code = "guardian_link_already_revoked" });
        var current = await access.Guardians.IgnoreQueryFilters().SingleAsync(x => x.ClubId == clubId && x.Id == row.link.GuardianId, ct);
        var now = DateTimeOffset.UtcNow; var actorId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        if (string.Equals(current.NormalizedEmail, email!.ToUpperInvariant(), StringComparison.Ordinal))
        {
            if (current.FullName != fullName)
            {
                current.FullName = fullName; current.UpdatedAt = now;
                access.FunctionalAuditEvents.Add(AccessAudit(context, clubId, disciplineId, "guardian.updated", current.Id, new { FullName = fullName }));
                await access.SaveChangesAsync(ct);
            }
            return Results.Ok(ToResponse(row.link, row.PlayerName, current));
        }
        var guardian = await EnsureGuardianAsync(access, context, clubId, disciplineId, fullName, email, now, ct);
        if (await sports.GuardianLinks.AnyAsync(x => x.EnrollmentId == row.link.EnrollmentId && x.GuardianId == guardian.Id && x.RevokedAt == null, ct))
            return Results.Conflict(new { code = "guardian_link_already_active" });
        row.link.RevokedAt = now; row.link.RevokedBy = actorId; row.link.RevocationReason = "Correo del responsable modificado";
        sports.AuditEvents.Add(SportsAudit(context, clubId, disciplineId, "guardian-link.revoked", row.link.Id,
            new { row.link.EnrollmentId, row.link.GuardianId, Reason = row.link.RevocationReason }));
        var replacement = new GuardianLink { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, EnrollmentId = row.link.EnrollmentId,
            GuardianId = guardian.Id, CreatedAt = now, CreatedBy = actorId };
        sports.GuardianLinks.Add(replacement); sports.AuditEvents.Add(LinkAudit(context, clubId, disciplineId, replacement));
        await sports.SaveChangesAsync(ct);
        return Results.Ok(ToResponse(replacement, row.PlayerName, guardian));
    }

    private static async Task<IResult> RevokeAsync(Guid linkId, RevokeGuardianLinkRequest request, HttpContext context, IAntiforgery antiforgery,
        AccessDbContext access, SportsDbContext sports, TenantContext tenant, CancellationToken ct)
    {
        if (!await HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (context.User.FindFirstValue("identity_type") != "tenant" || tenant.DisciplineId is not Guid disciplineId) return Results.Forbid();
        var reason = (request.Reason ?? string.Empty).Trim();
        if (reason.Length is < 3 or > 500)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["Indicá el motivo de la revocación (3 a 500 caracteres)."] });

        await BeginSportsScopeAsync(sports, tenant.ClubId, disciplineId, ct);
        var row = await (from link in sports.GuardianLinks
                         join enrollment in sports.Enrollments on new { link.ClubId, link.DisciplineId, Id = link.EnrollmentId }
                             equals new { enrollment.ClubId, enrollment.DisciplineId, enrollment.Id }
                         join profile in sports.PlayerProfiles on new { enrollment.ClubId, Id = enrollment.ProfileId }
                             equals new { profile.ClubId, profile.Id }
                         where link.Id == linkId
                         select new { link, PlayerName = profile.LastName + ", " + profile.FirstName }).SingleOrDefaultAsync(ct);
        if (row is null) { await sports.Database.RollbackTransactionAsync(ct); return Results.NotFound(); }
        if (row.link.RevokedAt is not null) { await sports.Database.RollbackTransactionAsync(ct); return Results.Conflict(new { code = "guardian_link_already_revoked" }); }
        var actorId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        row.link.RevokedAt = DateTimeOffset.UtcNow; row.link.RevokedBy = actorId; row.link.RevocationReason = reason;
        sports.AuditEvents.Add(SportsAudit(context, tenant.ClubId, disciplineId, "guardian-link.revoked", row.link.Id,
            new { row.link.EnrollmentId, row.link.GuardianId, Reason = reason }));
        await sports.SaveChangesAsync(ct);
        await sports.Database.CommitTransactionAsync(ct);
        var guardians = await GuardiansAsync(access, tenant.ClubId, [row.link.GuardianId], ct);
        return Results.Ok(ToResponse(row.link, row.PlayerName, guardians[row.link.GuardianId]));
    }

    /// <summary>
    /// Access ya tiene una transacción abierta por la autenticación; Sports se suma a esa conexión y transacción para que
    /// identidades y vínculos se confirmen juntos (el middleware confirma o revierte al final del request según el estado HTTP).
    /// </summary>
    internal static async Task JoinAccessTransactionAsync(AccessDbContext access, SportsDbContext sports, Guid clubId, Guid disciplineId, CancellationToken ct)
    {
        if (access.Database.CurrentTransaction is null) await access.Database.BeginTransactionAsync(ct);
        await access.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
        await access.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {disciplineId.ToString()}, true)", ct);
        sports.Database.SetDbConnection(access.Database.GetDbConnection());
        await sports.Database.UseTransactionAsync(access.Database.CurrentTransaction!.GetDbTransaction(), ct);
    }

    /// <summary>Busca el responsable del club por correo o lo crea (auditado). El correo ya debe venir validado.</summary>
    internal static async Task<Guardian> EnsureGuardianAsync(AccessDbContext access, HttpContext context, Guid clubId, Guid disciplineId,
        string fullName, string email, DateTimeOffset now, CancellationToken ct)
    {
        var normalizedEmail = email.ToUpperInvariant();
        var guardian = await access.Guardians.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.ClubId == clubId && x.NormalizedEmail == normalizedEmail, ct);
        if (guardian is not null) return guardian;
        guardian = new Guardian
        {
            Id = Guid.NewGuid(), ClubId = clubId, FullName = fullName, Email = email, NormalizedEmail = normalizedEmail,
            CreatedAt = now, CreatedBy = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!, UpdatedAt = now,
        };
        access.Guardians.Add(guardian);
        access.FunctionalAuditEvents.Add(AccessAudit(context, clubId, disciplineId, "guardian.created", guardian.Id,
            new { MaskedEmail = Portal.GuardianPortalSecurity.Mask(email) }));
        await access.SaveChangesAsync(ct);
        return guardian;
    }

    internal static SportsAuditEvent LinkAudit(HttpContext context, Guid clubId, Guid disciplineId, GuardianLink link) =>
        SportsAudit(context, clubId, disciplineId, "guardian-link.created", link.Id, new { link.EnrollmentId, link.GuardianId });

    private static async Task<Dictionary<Guid, Guardian>> GuardiansAsync(AccessDbContext access, Guid clubId, Guid[] ids, CancellationToken ct)
    {
        // No se usa TenantDatabaseScope: reiniciaría el ámbito de disciplina del TenantContext.
        if (access.Database.CurrentTransaction is null) await access.Database.BeginTransactionAsync(ct);
        await access.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
        return await access.Guardians.AsNoTracking().Where(x => ids.Contains(x.Id)).ToDictionaryAsync(x => x.Id, ct);
    }

    internal static string? NormalizeEmail(string? value)
    {
        var email = (value ?? string.Empty).Trim();
        if (email.Length is < 3 or > 320) return null;
        try
        {
            var address = new MailAddress(email);
            return address.Address == email && email.IndexOf('@', StringComparison.Ordinal) > 0 ? email : null;
        }
        catch (FormatException) { return null; }
    }

    private static GuardianLinkResponse ToResponse(GuardianLink link, string playerName, Guardian guardian) => new(link.Id, link.DisciplineId,
        link.EnrollmentId, playerName, guardian.Id, guardian.FullName, guardian.Email, guardian.EmailVerifiedAt is not null, link.CreatedAt,
        link.RevokedAt, link.RevocationReason);

    private static async Task BeginSportsScopeAsync(SportsDbContext sports, Guid clubId, Guid? disciplineId, CancellationToken ct)
    {
        await sports.Database.BeginTransactionAsync(ct);
        await sports.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
        await sports.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {(disciplineId?.ToString() ?? string.Empty)}, true)", ct);
    }

    private static async Task<bool> HasValidAntiforgeryAsync(IAntiforgery antiforgery, HttpContext context)
    { try { await antiforgery.ValidateRequestAsync(context); return true; } catch (AntiforgeryValidationException) { return false; } }

    private static SportsAuditEvent SportsAudit(HttpContext context, Guid clubId, Guid disciplineId, string action, Guid resourceId, object values) => new()
    {
        AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow, ClubId = clubId, DisciplineId = disciplineId,
        ActorId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!, ActorType = context.User.FindFirstValue(ClaimTypes.Role)!,
        SessionId = context.User.FindFirstValue("session_id"), Action = action, ResourceType = "GuardianLink",
        ResourceId = resourceId.ToString(), Result = "succeeded", NewValues = JsonSerializer.Serialize(values),
        CorrelationId = context.TraceIdentifier, SchemaVersion = 1,
    };

    private static FunctionalAuditEvent AccessAudit(HttpContext context, Guid clubId, Guid disciplineId, string action, Guid resourceId, object values) => new()
    {
        AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow, ClubId = clubId, DisciplineId = disciplineId,
        ActorId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!, ActorType = context.User.FindFirstValue(ClaimTypes.Role)!,
        SessionId = context.User.FindFirstValue("session_id"), Module = "Access", Action = action, ResourceType = "Guardian",
        ResourceId = resourceId.ToString(), Result = "succeeded", NewValues = JsonSerializer.Serialize(values),
        CorrelationId = context.TraceIdentifier, Channel = "administrative-api", SchemaVersion = 1,
    };
}
