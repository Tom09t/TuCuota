using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TuCuota.BuildingBlocks.Tenancy;

namespace TuCuota.Modules.Reconciliation.Persistence;

public sealed class ReconciliationDbContextFactory : IDesignTimeDbContextFactory<ReconciliationDbContext>
{
    public ReconciliationDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("TuCuota__PostgreSql__ConnectionString")
            ?? "Host=localhost;Port=5432;Database=tucuota;Username=postgres;Password=postgres";
        return new ReconciliationDbContext(new DbContextOptionsBuilder<ReconciliationDbContext>().UseNpgsql(connection).Options, new TenantContext());
    }
}
