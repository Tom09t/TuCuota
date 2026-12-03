using Microsoft.EntityFrameworkCore;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Commercial.Persistence;
using TuCuota.Modules.Commercial.Services;

namespace TuCuota.Api.Commercial;

/// <summary>
/// SPEC-005: la suspensión comercial bloquea altas y modificaciones administrativas del responsable suspendido.
/// Las consultas siguen disponibles y el superadministrador no queda alcanzado.
/// </summary>
public static class CommercialSuspensionGuard
{
    private static readonly string[] GuardedPrefixes = ["/api/sports", "/api/billing"];

    public static IApplicationBuilder UseCommercialSuspensionGuard(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        var tenant = context.RequestServices.GetRequiredService<TenantContext>();
        if (HttpMethods.IsGet(context.Request.Method) || HttpMethods.IsHead(context.Request.Method) || HttpMethods.IsOptions(context.Request.Method)
            || !tenant.HasTenant || !GuardedPrefixes.Any(prefix => context.Request.Path.StartsWithSegments(prefix, StringComparison.OrdinalIgnoreCase)))
        {
            await next(); return;
        }
        var db = context.RequestServices.GetRequiredService<CommercialDbContext>();
        bool suspended;
        await using (var transaction = await db.Database.BeginTransactionAsync(context.RequestAborted))
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {tenant.ClubId.ToString()}, true)", context.RequestAborted);
            var service = new SettlementService(db);
            suspended = tenant.DisciplineId is { } disciplineId
                ? await service.IsSuspendedAsync(disciplineId, context.RequestAborted)
                : await db.Suspensions.AnyAsync(x => x.DisciplineId == null && x.ReactivatedOn == null, context.RequestAborted);
            await transaction.CommitAsync(context.RequestAborted);
        }
        if (suspended)
        {
            context.Response.StatusCode = StatusCodes.Status423Locked;
            await context.Response.WriteAsJsonAsync(new { code = "commercial_suspension", message = "El responsable comercial está suspendido; sólo se permiten consultas." }, context.RequestAborted);
            return;
        }
        await next();
    });
}
