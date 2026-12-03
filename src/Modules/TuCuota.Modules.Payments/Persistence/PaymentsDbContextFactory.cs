using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TuCuota.BuildingBlocks.Tenancy;

namespace TuCuota.Modules.Payments.Persistence;

public sealed class PaymentsDbContextFactory : IDesignTimeDbContextFactory<PaymentsDbContext>
{
    public PaymentsDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("TuCuota__PostgreSql__ConnectionString")
            ?? "Host=localhost;Port=5432;Database=tucuota;Username=postgres;Password=postgres";
        return new PaymentsDbContext(new DbContextOptionsBuilder<PaymentsDbContext>().UseNpgsql(connection).Options, new TenantContext());
    }
}
