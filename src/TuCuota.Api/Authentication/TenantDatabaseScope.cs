using Microsoft.EntityFrameworkCore;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;

namespace TuCuota.Api.Authentication;

public static class TenantDatabaseScope
{
    public static async Task BeginAsync(AccessDbContext db, TenantContext tenant, Guid clubId, CancellationToken cancellationToken)
    {
        tenant.SetClub(clubId);
        if (db.Database.CurrentTransaction is null)
            await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT set_config('app.club_id', {clubId.ToString()}, true)", cancellationToken);
    }
}
