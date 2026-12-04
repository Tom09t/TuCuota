using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using TuCuota.Api.Authentication;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Guardians;
using TuCuota.Modules.Access.Persistence;

namespace TuCuota.Api.Portal;

public static class GuardianAuthentication
{
    public const string Scheme = "Guardian";
    public const string Policy = "Guardian";
    /// <summary>Nombre sin prefijo; el host agrega <c>__Host-</c> salvo en Desarrollo por HTTP.</summary>
    public const string CookieName = "TuCuota.Portal";
}

/// <summary>
/// Revalida la sesión del portal en cada request: revocación, inactividad (30 min) y duración absoluta (8 h) — D1.
/// Una sesión válida sólo identifica al responsable; los datos visibles dependen además de vínculos vigentes (AC-016-16).
/// </summary>
public sealed class GuardianCookieEvents(AccessDbContext db, TenantContext tenant, TimeProvider clock) : CookieAuthenticationEvents
{
    private static readonly TimeSpan TouchInterval = TimeSpan.FromMinutes(1);

    public override Task RedirectToLogin(RedirectContext<CookieAuthenticationOptions> context)
    { context.Response.StatusCode = StatusCodes.Status401Unauthorized; return Task.CompletedTask; }

    public override Task RedirectToAccessDenied(RedirectContext<CookieAuthenticationOptions> context)
    { context.Response.StatusCode = StatusCodes.Status403Forbidden; return Task.CompletedTask; }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var principal = context.Principal;
        if (principal?.FindFirstValue("identity_type") != "guardian"
            || !Guid.TryParse(principal.FindFirstValue("session_id"), out var sessionId)
            || !Guid.TryParse(principal.FindFirstValue("club_id"), out var clubId)
            || !Guid.TryParse(principal.FindFirstValue("guardian_id"), out var guardianId))
        {
            await RejectAsync(context);
            return;
        }

        var ct = context.HttpContext.RequestAborted;
        // Una cookie administrativa de otro club en el mismo navegador no puede mezclar ámbitos.
        if (tenant.HasTenant && tenant.ClubId != clubId) { context.RejectPrincipal(); return; }
        await TenantDatabaseScope.BeginAsync(db, tenant, clubId, ct);
        var now = clock.GetUtcNow();
        var session = await db.GuardianSessions.SingleOrDefaultAsync(item => item.Id == sessionId, ct);
        var clubIsActive = await db.Clubs.AsNoTracking().AnyAsync(item => item.Id == clubId && item.IsActive, ct);
        if (session is null || session.GuardianId != guardianId || session.RevokedAt is not null || session.ExpiresAt <= now
            || session.LastSeenAt + GuardianPortalPolicy.IdleTimeout <= now || !clubIsActive)
        {
            await RejectAsync(context);
            return;
        }
        if (now - session.LastSeenAt >= TouchInterval)
        {
            session.LastSeenAt = now;
            await db.SaveChangesAsync(ct);
        }
    }

    private static async Task RejectAsync(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(GuardianAuthentication.Scheme);
    }
}
