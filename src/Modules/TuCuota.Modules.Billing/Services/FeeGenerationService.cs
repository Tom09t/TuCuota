using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;

namespace TuCuota.Modules.Billing.Services;

public sealed record BillingEnrollmentSnapshot(Guid EnrollmentId, Guid CategoryId);

public static class BillingCalendar
{
    public static DateOnly DateInMonth(int year, int month, int configuredDay) =>
        new(year, month, Math.Min(configuredDay, DateTime.DaysInMonth(year, month)));
}

public sealed class FeeGenerationService(BillingDbContext db)
{
    public async Task<FeeGenerationRun> GenerateAsync(Guid clubId, Guid disciplineId, DateOnly period,
        DateTimeOffset scheduledAt, IReadOnlyCollection<BillingEnrollmentSnapshot> enrollments,
        string correlationId, CancellationToken cancellationToken)
    {
        var normalizedPeriod = new DateOnly(period.Year, period.Month, 1);
        var existing = await db.GenerationRuns.SingleOrDefaultAsync(x => x.ClubId == clubId && x.DisciplineId == disciplineId && x.Period == normalizedPeriod, cancellationToken);
        if (existing is not null) return existing;
        var configuration = await db.Configurations.SingleAsync(x => x.ClubId == clubId && x.DisciplineId == disciplineId, cancellationToken);
        var run = new FeeGenerationRun { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, Period = normalizedPeriod,
            Status = "Running", ScheduledAt = scheduledAt, StartedAt = DateTimeOffset.UtcNow, GeneratedCount = 0 };
        db.GenerationRuns.Add(run);
        foreach (var enrollment in enrollments.OrderBy(x => x.EnrollmentId))
        {
            var price = await db.CategoryPrices.Where(x => x.ClubId == clubId && x.DisciplineId == disciplineId
                    && x.CategoryId == enrollment.CategoryId && x.EffectiveFrom <= normalizedPeriod)
                .OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(cancellationToken);
            if (price is null) continue;
            db.Fees.Add(new Fee { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId,
                EnrollmentId = enrollment.EnrollmentId, CategoryId = enrollment.CategoryId, CategoryPriceVersionId = price.Id,
                GenerationRunId = run.Id, Period = normalizedPeriod,
                DueDate = BillingCalendar.DateInMonth(period.Year, period.Month, configuration.DueDay),
                BaseAmount = price.Amount, Amount = price.Amount, Currency = price.Currency, Status = "Pending", CreatedAt = DateTimeOffset.UtcNow });
            run.GeneratedCount++;
        }
        run.Status = "Completed"; run.CompletedAt = DateTimeOffset.UtcNow;
        db.AuditEvents.Add(new BillingAuditEvent { AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow,
            ClubId = clubId, DisciplineId = disciplineId, ActorId = "worker", ActorType = "System", Action = "fees.generated",
            ResourceType = "FeeGenerationRun", ResourceId = run.Id.ToString(), Result = "succeeded",
            NewValues = JsonSerializer.Serialize(new { run.Period, run.GeneratedCount }), CorrelationId = correlationId, SchemaVersion = 1 });
        await db.SaveChangesAsync(cancellationToken);
        return run;
    }
}
