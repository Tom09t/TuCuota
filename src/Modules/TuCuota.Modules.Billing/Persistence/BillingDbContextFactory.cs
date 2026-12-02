using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TuCuota.BuildingBlocks.Tenancy;

namespace TuCuota.Modules.Billing.Persistence;

public sealed class BillingDbContextFactory : IDesignTimeDbContextFactory<BillingDbContext>
{
    public BillingDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("TuCuota__PostgreSql__ConnectionString")
            ?? "Host=localhost;Port=5432;Database=tucuota;Username=postgres;Password=postgres";
        return new BillingDbContext(new DbContextOptionsBuilder<BillingDbContext>().UseNpgsql(connection).Options, new TenantContext());
    }
}
