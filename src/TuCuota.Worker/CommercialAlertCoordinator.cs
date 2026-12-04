using Microsoft.EntityFrameworkCore;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Commercial.Persistence;
using TuCuota.Modules.Commercial.Services;
using Quartz;

namespace TuCuota.Worker;

/// <summary>Proceso comercial diario por club: cierre mensual, liquidaciones vencidas y alertas (SPEC-005/007). Nunca suspende.</summary>
public sealed class CommercialAlertCoordinator(IServiceScopeFactory scopeFactory, TimeProvider timeProvider)
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    public async Task<int> ScanAsync(CancellationToken cancellationToken)
    {
        List<Guid> clubs;
        await using (var discovery = scopeFactory.CreateAsyncScope())
            clubs = await discovery.ServiceProvider.GetRequiredService<AccessDbContext>().Clubs.IgnoreQueryFilters().Select(x => x.Id).ToListAsync(cancellationToken);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), Zone).DateTime);
        var created = 0;
        foreach (var clubId in clubs)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<TenantContext>().SetClub(clubId);
            var db = scope.ServiceProvider.GetRequiredService<CommercialDbContext>();
            await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", cancellationToken);
            // Cierre del mes anterior (idempotente; corre desde el día 1 a las 03:00), vencimiento de liquidaciones y alertas.
            var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await new SettlementService(db).CloseDueMonthsAsync(today, (month, ct) => PaidFeesAsync(billing, clubId, month, ct), cancellationToken);
            await new SettlementService(db).ProcessOverdueAsync(today, cancellationToken);
            created += await new CommercialAlertService(db).ProcessAsync(today, cancellationToken);
            await db.Database.CommitTransactionAsync(cancellationToken);
        }
        return created;
    }

    /// <summary>
    /// Cuotas pagadas (por plataforma o por fuera) cuya cancelación cayó en el mes civil de Buenos Aires. Una cuota revertida vuelve a
    /// pendiente y deja de contar. Es la base del porcentaje mínimo y de la cuota promedio (2026-12-04).
    /// </summary>
    public static async Task<IReadOnlyList<PaidFee>> PaidFeesAsync(BillingDbContext billing, Guid clubId, DateOnly month, CancellationToken ct)
    {
        var from = new DateTimeOffset(month.ToDateTime(TimeOnly.MinValue), Zone.GetUtcOffset(month.ToDateTime(TimeOnly.MinValue)));
        var nextMonth = month.AddMonths(1).ToDateTime(TimeOnly.MinValue);
        var to = new DateTimeOffset(nextMonth, Zone.GetUtcOffset(nextMonth));
        await using var transaction = await billing.Database.BeginTransactionAsync(ct);
        await billing.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
        await billing.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {string.Empty}, true)", ct);
        var fees = await billing.Fees.AsNoTracking().Where(x => x.Status == FeeStatuses.Paid && x.SettledAt >= from && x.SettledAt < to)
            .Select(x => new PaidFee(x.DisciplineId, x.Amount)).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return fees;
    }
}

[DisallowConcurrentExecution]
public sealed class CommercialAlertJob(CommercialAlertCoordinator coordinator) : IJob
{
    public Task Execute(IJobExecutionContext context) => coordinator.ScanAsync(context.CancellationToken);
}
