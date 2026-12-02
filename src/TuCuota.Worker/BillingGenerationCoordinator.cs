using Microsoft.EntityFrameworkCore;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Billing.Services;
using TuCuota.Modules.Commercial.Persistence;
using TuCuota.Modules.Commercial.Services;
using TuCuota.Modules.Sports.Persistence;

namespace TuCuota.Worker;

public sealed partial class BillingGenerationCoordinator(IServiceScopeFactory scopeFactory, TimeProvider timeProvider, ILogger<BillingGenerationCoordinator> logger)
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
            var correlationId = Guid.NewGuid().ToString("N");
            DateOnly? period = null; var now = timeProvider.GetUtcNow();
            try
            {
                period = await ProcessAsync(clubId, disciplineId, now, correlationId, cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                LogGenerationFailed(logger, exception, disciplineId, correlationId);
                await TryRecordFailureAsync(clubId, disciplineId, period ?? BillingCalendar.LocalDate(now), now,
                    exception.GetType().Name, correlationId, cancellationToken);
            }
        }
    }

    private async Task<DateOnly?> ProcessAsync(Guid clubId, Guid disciplineId, DateTimeOffset now, string correlationId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var tenant = scope.ServiceProvider.GetRequiredService<TenantContext>(); tenant.SetDiscipline(clubId, disciplineId);
        var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
        await billing.Database.BeginTransactionAsync(cancellationToken); await SetScope(billing, clubId, disciplineId, cancellationToken);
        var configuration = await billing.Configurations.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (configuration is null) { await billing.Database.CommitTransactionAsync(cancellationToken); return null; }
        var zone = TimeZoneInfo.FindSystemTimeZoneById(configuration.TimeZoneId);
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var period = new DateOnly(local.Year, local.Month, 1);
        var generationDate = BillingCalendar.DateInMonth(local.Year, local.Month, configuration.GenerationDay);
        // Recupera el período si el día de generación ya pasó y todavía no existe una ejecución exitosa.
        var settled = await billing.GenerationRuns.AsNoTracking().AnyAsync(x => x.Period == period
            && (x.Status == FeeGenerationRunStatus.Completed || x.Status == FeeGenerationRunStatus.CompletedWithErrors), cancellationToken);
        await billing.Database.CommitTransactionAsync(cancellationToken);
        if (settled || DateOnly.FromDateTime(local.DateTime) < generationDate) return period;
        // SPEC-005: la suspensión comercial del responsable bloquea la generación; el período queda sin cuotas salvo regularización.
        var commercial = scope.ServiceProvider.GetRequiredService<CommercialDbContext>();
        await commercial.Database.BeginTransactionAsync(cancellationToken);
        await commercial.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", cancellationToken);
        var suspended = await new SettlementService(commercial).IsSuspendedAsync(disciplineId, cancellationToken);
        await commercial.Database.CommitTransactionAsync(cancellationToken);
        if (suspended) return period;

        var sports = scope.ServiceProvider.GetRequiredService<SportsDbContext>();
        await sports.Database.BeginTransactionAsync(cancellationToken); await SetScope(sports, clubId, disciplineId, cancellationToken);
        var start = new DateTimeOffset(local.Year, local.Month, 1, 0, 0, 0, zone.GetUtcOffset(new DateTime(local.Year, local.Month, 1))).ToUniversalTime();
        var generationDateTime = generationDate.ToDateTime(TimeOnly.MinValue);
        var eligibilityCutoff = new DateTimeOffset(generationDateTime, zone.GetUtcOffset(generationDateTime)).ToUniversalTime();
        // Habilitada al comienzo del día de generación, aunque la ejecución sea posterior.
        var active = await sports.Enrollments.AsNoTracking().Where(x => x.CreatedAt < eligibilityCutoff
            && (x.IsActive || (x.InactivatedAt != null && x.InactivatedAt >= eligibilityCutoff))).ToListAsync(cancellationToken);
        var changes = await sports.CategoryChanges.AsNoTracking().Where(x => x.ChangedAt >= start).OrderBy(x => x.ChangedAt).ToListAsync(cancellationToken);
        var snapshots = active.Select(enrollment => new BillingEnrollmentSnapshot(enrollment.Id,
            changes.FirstOrDefault(change => change.EnrollmentId == enrollment.Id)?.PreviousCategoryId ?? enrollment.CategoryId)).ToList();
        await sports.Database.CommitTransactionAsync(cancellationToken);
        await billing.Database.BeginTransactionAsync(cancellationToken); await SetScope(billing, clubId, disciplineId, cancellationToken);
        var service = new FeeGenerationService(billing);
        await service.GenerateAsync(clubId, disciplineId, period, now, snapshots, correlationId, cancellationToken);
        await billing.Database.CommitTransactionAsync(cancellationToken);
        return period;
    }

    private async Task TryRecordFailureAsync(Guid clubId, Guid disciplineId, DateOnly period, DateTimeOffset now,
        string errorCode, string correlationId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var tenant = scope.ServiceProvider.GetRequiredService<TenantContext>(); tenant.SetDiscipline(clubId, disciplineId);
            var billing = scope.ServiceProvider.GetRequiredService<BillingDbContext>();
            await billing.Database.BeginTransactionAsync(cancellationToken); await SetScope(billing, clubId, disciplineId, cancellationToken);
            await new FeeGenerationService(billing).RecordFailureAsync(clubId, disciplineId, period, now, errorCode, correlationId, cancellationToken);
            await billing.Database.CommitTransactionAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogFailureNotRecorded(logger, exception, disciplineId, correlationId);
        }
    }

    [LoggerMessage(EventId = 4100, Level = LogLevel.Error, Message = "Fee generation failed for discipline {DisciplineId} (correlation {CorrelationId}).")]
    private static partial void LogGenerationFailed(ILogger logger, Exception exception, Guid disciplineId, string correlationId);

    [LoggerMessage(EventId = 4101, Level = LogLevel.Error, Message = "Could not record failed fee generation for discipline {DisciplineId} (correlation {CorrelationId}).")]
    private static partial void LogFailureNotRecorded(ILogger logger, Exception exception, Guid disciplineId, string correlationId);

    private static async Task SetScope(DbContext db, Guid clubId, Guid disciplineId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {disciplineId.ToString()}, true)", ct);
    }
}
