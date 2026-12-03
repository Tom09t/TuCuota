using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TuCuota.BuildingBlocks.Tenancy;

namespace TuCuota.Modules.Notifications.Persistence;

public sealed class NotificationsDbContextFactory : IDesignTimeDbContextFactory<NotificationsDbContext>
{
    public NotificationsDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("TuCuota__PostgreSql__ConnectionString")
            ?? "Host=localhost;Port=5432;Database=tucuota;Username=postgres;Password=postgres";
        return new NotificationsDbContext(new DbContextOptionsBuilder<NotificationsDbContext>().UseNpgsql(connection).Options, new TenantContext());
    }
}
