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
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");
    public DateTimeOffset GetUtcNow() => timeProvider.GetUtcNow();
    /// <summary>Fecha civil de facturación en America/Argentina/Buenos_Aires.</summary>
    public DateOnly Today() => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), Zone).DateTime);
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
        var policyVersion = await db.LateChargePolicies.Where(x => x.ClubId == clubId && x.DisciplineId == disciplineId)
            .OrderByDescending(x => x.Number).FirstOrDefaultAsync(cancellationToken);
        var policy = LateChargePolicySnapshot.From(policyVersion);
        var enrollmentIds = enrollments.Select(x => x.EnrollmentId).ToList();
        var benefits = await db.Benefits.Where(x => x.ClubId == clubId && x.DisciplineId == disciplineId && enrollmentIds.Contains(x.EnrollmentId)
            && x.Status == BenefitStatuses.Active && x.StartPeriod <= normalizedPeriod && (x.EndPeriod == null || x.EndPeriod >= normalizedPeriod))
            .ToListAsync(cancellationToken);
        var ruleIds = benefits.Where(x => x.ScholarshipRuleVersionId != null).Select(x => x.ScholarshipRuleVersionId!.Value).ToList();
        var rules = await db.ScholarshipRules.Where(x => ruleIds.Contains(x.Id)).ToDictionaryAsync(x => x.Id, cancellationToken);
        foreach (var enrollment in enrollments.OrderBy(x => x.EnrollmentId))
        {
            if (existingEnrollments.Contains(enrollment.EnrollmentId)) continue;
            var price = await db.CategoryPrices.Where(x => x.ClubId == clubId && x.DisciplineId == disciplineId
                    && x.CategoryId == enrollment.CategoryId && x.EffectiveFrom <= normalizedPeriod)
                .OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(cancellationToken);
            if (price is null) { withoutPrice.Add(enrollment.EnrollmentId); continue; }
            var benefit = benefits.SingleOrDefault(x => x.EnrollmentId == enrollment.EnrollmentId);
            var rule = benefit?.ScholarshipRuleVersionId is { } ruleId ? rules[ruleId] : null;
            var (kind, value) = BenefitCalculator.Resolve(benefit, rule);
            db.Fees.Add(new Fee { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId,
                EnrollmentId = enrollment.EnrollmentId, CategoryId = enrollment.CategoryId, CategoryPriceVersionId = price.Id,
                GenerationRunId = run.Id, Period = normalizedPeriod,
                DueDate = BillingCalendar.DateInMonth(period.Year, period.Month, configuration.DueDay),
                BaseAmount = price.Amount, Amount = BenefitCalculator.Apply(price.Amount, kind, value), Currency = price.Currency,
                Status = "Pending", CreatedAt = DateTimeOffset.UtcNow, BenefitId = benefit?.Id, BenefitKind = benefit?.Kind, BenefitValue = value,
                ScholarshipRuleVersionId = rule?.Id, LateChargePolicyVersionId = policyVersion?.Id, LateChargeEnabled = policy.Enabled,
                LateChargeGraceDays = policy.GraceDays, LateChargeMode = policy.Mode, LateChargeFixedAmount = policy.FixedAmount,
                LateChargePercentage = policy.Percentage, LateChargeTiers = policyVersion?.Tiers, Version = 1 });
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

    /// <summary>
    /// CON-027: al reactivar una inscripción en un mes cuya generación ya corrió, se le genera la cuota de ese mes (una sola vez).
    /// Si la generación del mes todavía no corrió no hace nada: la incluirá el proceso automático. Devuelve la cuota creada o null.
    /// </summary>
    public async Task<Fee?> GenerateForReactivationAsync(Guid clubId, Guid disciplineId, DateOnly period, BillingEnrollmentSnapshot enrollment,
        string actorId, string correlationId, CancellationToken cancellationToken)
    {
        var normalizedPeriod = new DateOnly(period.Year, period.Month, 1);
        var run = await db.GenerationRuns.SingleOrDefaultAsync(x => x.ClubId == clubId && x.DisciplineId == disciplineId && x.Period == normalizedPeriod, cancellationToken);
        if (run is null || (run.Status != FeeGenerationRunStatus.Completed && run.Status != FeeGenerationRunStatus.CompletedWithErrors)) return null;
        if (await db.Fees.AnyAsync(x => x.ClubId == clubId && x.DisciplineId == disciplineId && x.Period == normalizedPeriod
            && x.EnrollmentId == enrollment.EnrollmentId, cancellationToken)) return null;
        var configuration = await db.Configurations.SingleOrDefaultAsync(x => x.ClubId == clubId && x.DisciplineId == disciplineId, cancellationToken);
        if (configuration is null) return null;
        var price = await db.CategoryPrices.Where(x => x.ClubId == clubId && x.DisciplineId == disciplineId
                && x.CategoryId == enrollment.CategoryId && x.EffectiveFrom <= normalizedPeriod)
            .OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(cancellationToken);
        if (price is null) return null;
        var policyVersion = await db.LateChargePolicies.Where(x => x.ClubId == clubId && x.DisciplineId == disciplineId)
            .OrderByDescending(x => x.Number).FirstOrDefaultAsync(cancellationToken);
        var policy = LateChargePolicySnapshot.From(policyVersion);
        var benefit = await db.Benefits.SingleOrDefaultAsync(x => x.ClubId == clubId && x.DisciplineId == disciplineId && x.EnrollmentId == enrollment.EnrollmentId
            && x.Status == BenefitStatuses.Active && x.StartPeriod <= normalizedPeriod && (x.EndPeriod == null || x.EndPeriod >= normalizedPeriod), cancellationToken);
        var rule = benefit?.ScholarshipRuleVersionId is { } ruleId ? await db.ScholarshipRules.SingleAsync(x => x.Id == ruleId, cancellationToken) : null;
        var (kind, value) = BenefitCalculator.Resolve(benefit, rule);
        var fee = new Fee { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId,
            EnrollmentId = enrollment.EnrollmentId, CategoryId = enrollment.CategoryId, CategoryPriceVersionId = price.Id,
            GenerationRunId = run.Id, Period = normalizedPeriod,
            DueDate = BillingCalendar.DateInMonth(period.Year, period.Month, configuration.DueDay),
            BaseAmount = price.Amount, Amount = BenefitCalculator.Apply(price.Amount, kind, value), Currency = price.Currency,
            Status = "Pending", CreatedAt = DateTimeOffset.UtcNow, BenefitId = benefit?.Id, BenefitKind = benefit?.Kind, BenefitValue = value,
            ScholarshipRuleVersionId = rule?.Id, LateChargePolicyVersionId = policyVersion?.Id, LateChargeEnabled = policy.Enabled,
            LateChargeGraceDays = policy.GraceDays, LateChargeMode = policy.Mode, LateChargeFixedAmount = policy.FixedAmount,
            LateChargePercentage = policy.Percentage, LateChargeTiers = policyVersion?.Tiers, Version = 1 };
        db.Fees.Add(fee); run.GeneratedCount++;
        db.AuditEvents.Add(new BillingAuditEvent { AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow,
            ClubId = clubId, DisciplineId = disciplineId, ActorId = actorId, ActorType = "DisciplineAdministrator", Action = "fee.generated-on-reactivation",
            ResourceType = "Fee", ResourceId = fee.Id.ToString(), Result = "succeeded",
            NewValues = JsonSerializer.Serialize(new { fee.EnrollmentId, fee.Period, fee.Amount }), CorrelationId = correlationId, SchemaVersion = 1 });
        await db.SaveChangesAsync(cancellationToken);
        return fee;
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
