using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;

namespace TuCuota.Modules.Billing.Services;

public sealed record BillingEnrollmentSnapshot(Guid EnrollmentId, Guid CategoryId);

public static class BillingCalendar
{
    public const string DefaultTimeZoneId = "America/Argentina/Buenos_Aires";

    public static DateOnly DateInMonth(int year, int month, int configuredDay) =>
        new(year, month, Math.Min(configuredDay, DateTime.DaysInMonth(year, month)));

    public static DateOnly LocalDate(DateTimeOffset utcNow, string timeZoneId = DefaultTimeZoneId) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(utcNow, TimeZoneInfo.FindSystemTimeZoneById(timeZoneId)).DateTime);
}

/// <summary>Reloj de facturación; se reemplaza en pruebas sin alterar el reloj de sesiones.</summary>
public sealed class BillingClock(TimeProvider timeProvider)
{
    public DateTimeOffset GetUtcNow() => timeProvider.GetUtcNow();
}

public static class FeeGenerationRunStatus
{
    public const string Running = "Running";
    public const string Completed = "Completed";
    public const string CompletedWithErrors = "CompletedWithErrors";
    public const string Failed = "Failed";
}

public sealed class FeeGenerationService(BillingDbContext db)
{
    public const string MissingCategoryPrice = "missing_category_price";

    public async Task<FeeGenerationRun> GenerateAsync(Guid clubId, Guid disciplineId, DateOnly period,
        DateTimeOffset scheduledAt, IReadOnlyCollection<BillingEnrollmentSnapshot> enrollments,
        string correlationId, CancellationToken cancellationToken)
    {
        var normalizedPeriod = new DateOnly(period.Year, period.Month, 1);
        var run = await db.GenerationRuns.SingleOrDefaultAsync(x => x.ClubId == clubId && x.DisciplineId == disciplineId && x.Period == normalizedPeriod, cancellationToken);
        if (run is not null && run.Status != FeeGenerationRunStatus.Failed) return run;
        var configuration = await db.Configurations.SingleAsync(x => x.ClubId == clubId && x.DisciplineId == disciplineId, cancellationToken);
        if (run is null)
        {
            run = new FeeGenerationRun { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, Period = normalizedPeriod,
                Status = FeeGenerationRunStatus.Running, ScheduledAt = scheduledAt, StartedAt = DateTimeOffset.UtcNow, GeneratedCount = 0 };
            db.GenerationRuns.Add(run);
        }
        else
        {
            run.Status = FeeGenerationRunStatus.Running; run.StartedAt = DateTimeOffset.UtcNow; run.CompletedAt = null; run.ErrorCode = null;
        }
        var existingEnrollments = (await db.Fees.Where(x => x.ClubId == clubId && x.DisciplineId == disciplineId && x.Period == normalizedPeriod)
            .Select(x => x.EnrollmentId).ToListAsync(cancellationToken)).ToHashSet();
        var withoutPrice = new List<Guid>();
        foreach (var enrollment in enrollments.OrderBy(x => x.EnrollmentId))
        {
            if (existingEnrollments.Contains(enrollment.EnrollmentId)) continue;
            var price = await db.CategoryPrices.Where(x => x.ClubId == clubId && x.DisciplineId == disciplineId
                    && x.CategoryId == enrollment.CategoryId && x.EffectiveFrom <= normalizedPeriod)
                .OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(cancellationToken);
            if (price is null) { withoutPrice.Add(enrollment.EnrollmentId); continue; }
            db.Fees.Add(new Fee { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId,
                EnrollmentId = enrollment.EnrollmentId, CategoryId = enrollment.CategoryId, CategoryPriceVersionId = price.Id,
                GenerationRunId = run.Id, Period = normalizedPeriod,
                DueDate = BillingCalendar.DateInMonth(period.Year, period.Month, configuration.DueDay),
                BaseAmount = price.Amount, Amount = price.Amount, Currency = price.Currency, Status = "Pending", CreatedAt = DateTimeOffset.UtcNow });
            run.GeneratedCount++;
        }
        run.Status = withoutPrice.Count == 0 ? FeeGenerationRunStatus.Completed : FeeGenerationRunStatus.CompletedWithErrors;
        run.ErrorCode = withoutPrice.Count == 0 ? null : MissingCategoryPrice;
        run.CompletedAt = DateTimeOffset.UtcNow;
        db.AuditEvents.Add(new BillingAuditEvent { AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow,
            ClubId = clubId, DisciplineId = disciplineId, ActorId = "worker", ActorType = "System", Action = "fees.generated",
            ResourceType = "FeeGenerationRun", ResourceId = run.Id.ToString(), Result = withoutPrice.Count == 0 ? "succeeded" : "succeeded_with_errors",
            NewValues = JsonSerializer.Serialize(new { run.Period, run.GeneratedCount, run.Status, run.ErrorCode, EnrollmentsWithoutPrice = withoutPrice }),
            CorrelationId = correlationId, SchemaVersion = 1 });
        await db.SaveChangesAsync(cancellationToken);
        return run;
    }

    public async Task<FeeGenerationRun> RecordFailureAsync(Guid clubId, Guid disciplineId, DateOnly period,
        DateTimeOffset scheduledAt, string errorCode, string correlationId, CancellationToken cancellationToken)
    {
        var normalizedPeriod = new DateOnly(period.Year, period.Month, 1);
        var now = DateTimeOffset.UtcNow;
        var run = await db.GenerationRuns.SingleOrDefaultAsync(x => x.ClubId == clubId && x.DisciplineId == disciplineId && x.Period == normalizedPeriod, cancellationToken);
        if (run is null)
        {
            run = new FeeGenerationRun { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, Period = normalizedPeriod,
                Status = FeeGenerationRunStatus.Failed, ScheduledAt = scheduledAt, StartedAt = now, CompletedAt = now, GeneratedCount = 0, ErrorCode = errorCode };
            db.GenerationRuns.Add(run);
        }
        else if (run.Status is FeeGenerationRunStatus.Completed or FeeGenerationRunStatus.CompletedWithErrors) return run;
        else { run.Status = FeeGenerationRunStatus.Failed; run.CompletedAt = now; run.ErrorCode = errorCode; }
        db.AuditEvents.Add(new BillingAuditEvent { AuditId = Guid.NewGuid(), OccurredAt = now,
            ClubId = clubId, DisciplineId = disciplineId, ActorId = "worker", ActorType = "System", Action = "fees.generation-failed",
            ResourceType = "FeeGenerationRun", ResourceId = run.Id.ToString(), Result = "failed",
            NewValues = JsonSerializer.Serialize(new { run.Period, run.ErrorCode }), CorrelationId = correlationId, SchemaVersion = 1 });
        await db.SaveChangesAsync(cancellationToken);
        return run;
    }
}
