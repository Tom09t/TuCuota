using Microsoft.EntityFrameworkCore;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Billing.Services;
using TuCuota.Modules.Sports.Persistence;

namespace TuCuota.Worker;

public sealed class BillingGenerationCoordinator(IServiceScopeFactory scopeFactory, TimeProvider timeProvider)
{
    public async Task ScanAsync(CancellationToken cancellationToken)
    {
        List<Guid> clubs;
        await using (var discovery = scopeFactory.CreateAsyncScope())
        {
            var access = discovery.ServiceProvider.GetRequiredService<AccessDbContext>();
            clubs = await access.Clubs.IgnoreQueryFilters().Where(x => x.IsActive).Select(x => x.Id).ToListAsync(cancellationToken);
        }
        var scopes = new List<(Guid ClubId, Guid DisciplineId)>();
        foreach (var clubId in clubs)
        {
            await using var discovery = scopeFactory.CreateAsyncScope();
            var tenant = discovery.ServiceProvider.GetRequiredService<TenantContext>(); tenant.SetClub(clubId);
            var access = discovery.ServiceProvider.GetRequiredService<AccessDbContext>();
            await access.Database.BeginTransactionAsync(cancellationToken);
            await access.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", cancellationToken);
            var disciplines = await access.Disciplines.AsNoTracking().Where(x => x.IsActive).Select(x => x.Id).ToListAsync(cancellationToken);
            await access.Database.CommitTransactionAsync(cancellationToken);
            scopes.AddRange(disciplines.Select(disciplineId => (clubId, disciplineId)));
        }
        foreach (var (clubId, disciplineId) in scopes)
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var tenant = scope.ServiceProvider.GetRequiredService<TenantContext>(); tenant.SetDiscipline(clubId, disciplineId);
            var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await billing.Database.BeginTransactionAsync(cancellationToken); await SetScope(billing, clubId, disciplineId, cancellationToken);
            var configuration = await billing.Configurations.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            await billing.Database.CommitTransactionAsync(cancellationToken); if (configuration is null) continue;
            var zone = TimeZoneInfo.FindSystemTimeZoneById(configuration.TimeZoneId);
            var now = timeProvider.GetUtcNow(); var local = TimeZoneInfo.ConvertTime(now, zone);
            var generationDate = BillingCalendar.DateInMonth(local.Year, local.Month, configuration.GenerationDay);
            if (DateOnly.FromDateTime(local.DateTime) != generationDate) continue;
            var sports = scope.ServiceProvider.GetRequiredService<SportsDbContext>();
            await sports.Database.BeginTransactionAsync(cancellationToken); await SetScope(sports, clubId, disciplineId, cancellationToken);
            var start = new DateTimeOffset(local.Year, local.Month, 1, 0, 0, 0, local.Offset).ToUniversalTime();
            var eligibilityCutoff = new DateTimeOffset(generationDate.Year, generationDate.Month, generationDate.Day, 0, 0, 0, local.Offset).ToUniversalTime();
            var active = await sports.Enrollments.AsNoTracking().Where(x => x.IsActive && x.CreatedAt < eligibilityCutoff).ToListAsync(cancellationToken);
            var changes = await sports.CategoryChanges.AsNoTracking().Where(x => x.ChangedAt >= start).OrderBy(x => x.ChangedAt).ToListAsync(cancellationToken);
            var snapshots = active.Select(enrollment => new BillingEnrollmentSnapshot(enrollment.Id,
                changes.FirstOrDefault(change => change.EnrollmentId == enrollment.Id)?.PreviousCategoryId ?? enrollment.CategoryId)).ToList();
            await sports.Database.CommitTransactionAsync(cancellationToken);
            await billing.Database.BeginTransactionAsync(cancellationToken); await SetScope(billing, clubId, disciplineId, cancellationToken);
            var service = new FeeGenerationService(billing);
            await service.GenerateAsync(clubId, disciplineId, new DateOnly(local.Year, local.Month, 1), now, snapshots, Guid.NewGuid().ToString("N"), cancellationToken);
            await billing.Database.CommitTransactionAsync(cancellationToken);
        }
    }

    private static async Task SetScope(DbContext db, Guid clubId, Guid disciplineId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {disciplineId.ToString()}, true)", ct);
    }
}
