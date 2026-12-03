using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TuCuota.BuildingBlocks.Tenancy;

namespace TuCuota.Modules.Commercial.Persistence;

public sealed class CommercialDbContextFactory : IDesignTimeDbContextFactory<CommercialDbContext>
{
    public CommercialDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("TuCuota__PostgreSql__ConnectionString")
            ?? "Host=localhost;Port=5432;Database=tucuota;Username=postgres;Password=postgres";
        return new CommercialDbContext(new DbContextOptionsBuilder<CommercialDbContext>().UseNpgsql(connection).Options, new TenantContext());
    }
}
