using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using TuCuota.Modules.Access.Persistence;
using TuCuota.BuildingBlocks.Tenancy;

namespace TuCuota.Api.Authentication;

public sealed class AdministrativeCookieEvents(AccessDbContext db, TenantContext tenant) : CookieAuthenticationEvents
{
    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; }

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context)
    { context.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var sessionValue = context.Principal?.FindFirstValue("session_id");
        if (!Guid.TryParse(sessionValue, out var sessionId))
        {
            await RejectAsync(context);
            return;
        }

        var now = DateTimeOffset.UtcNow;
        if (context.Principal?.FindFirstValue("identity_type") == "tenant")
        {
            if (!Guid.TryParse(context.Principal.FindFirstValue("club_id"), out var clubId))
            {
                await RejectAsync(context);
                return;
            }
            await TenantDatabaseScope.BeginAsync(db, tenant, clubId, context.HttpContext.RequestAborted);
            Guid? disciplineId = null;
            if (context.Principal.FindFirstValue(ClaimTypes.Role) == "DisciplineAdministrator")
            {
                if (!Guid.TryParse(context.Principal.FindFirstValue("discipline_id"), out var parsedDisciplineId))
                {
                    await RejectAsync(context);
                    return;
                }
                disciplineId = parsedDisciplineId;
                tenant.SetDiscipline(clubId, parsedDisciplineId);
            }
            var tenantSession = await db.TenantAdministrativeSessions.Include(item => item.Account)
                .SingleOrDefaultAsync(item => item.Id == sessionId, context.HttpContext.RequestAborted);
            var clubIsActive = await db.Clubs.AsNoTracking().AnyAsync(item => item.Id == clubId && item.IsActive,
                context.HttpContext.RequestAborted);
            var disciplineIsActive = disciplineId is null || await db.Disciplines.AsNoTracking().AnyAsync(
                item => item.Id == disciplineId && item.IsActive, context.HttpContext.RequestAborted);
            if (tenantSession is null || tenantSession.RevokedAt is not null || tenantSession.ExpiresAt <= now
                || !tenantSession.Account.IsActive || tenantSession.Account.LockoutEnd > now
                || tenantSession.SecurityStamp != tenantSession.Account.SecurityStamp || !clubIsActive || !disciplineIsActive
                || tenantSession.Account.DisciplineId != disciplineId)
                await RejectAsync(context);
            return;
        }
        var session = await db.AdministrativeSessions
            .Include(item => item.Administrator)
            .SingleOrDefaultAsync(item => item.Id == sessionId, context.HttpContext.RequestAborted);
        if (session is null || session.RevokedAt is not null || session.ExpiresAt <= now
            || !session.Administrator.IsActive || session.SecurityStamp != session.Administrator.SecurityStamp)
        {
            await RejectAsync(context);
        }
    }

    private static async Task RejectAsync(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync();
    }
}

