using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TuCuota.BuildingBlocks.Tenancy;

namespace TuCuota.Modules.Sports.Persistence;

public sealed class SportsDbContextFactory : IDesignTimeDbContextFactory<SportsDbContext>
{
    public SportsDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("TUCUOTA_DESIGN_CONNECTION")
            ?? "Host=localhost;Database=tucuota;Username=postgres;Password=postgres";
        var options = new DbContextOptionsBuilder<SportsDbContext>().UseNpgsql(connection,
            npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history", "sports")).Options;
        return new SportsDbContext(options, TenantContext.Global());
    }
}
