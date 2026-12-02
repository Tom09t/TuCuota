using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;

namespace TuCuota.Modules.Billing.Services;

public sealed record RegularizationResult(BenefitOutcome Outcome, FeeRegularization? Regularization = null, string? Error = null, long? CurrentVersion = null,
    int PublishedFees = 0);

/// <summary>
/// Regularización controlada de meses omitidos por suspensión comercial (SPEC-005). La propuesta no es cobrable; al confirmarse
/// publica cuotas con las condiciones económicas de cada período sin duplicar cuotas existentes ni bloquear la generación vigente.
/// </summary>
public sealed class FeeRegularizationService(BillingDbContext db)
{
    public const string RegularizedRun = "Regularized";

    public async Task<RegularizationResult> PrepareAsync(Guid clubId, Guid disciplineId, IReadOnlyDictionary<DateOnly, IReadOnlyCollection<BillingEnrollmentSnapshot>> months,
        BillingActor actor, CancellationToken ct)
    {
        if (months.Count == 0) return new(BenefitOutcome.Invalid, Error: "No hay meses habilitados para regularizar.");
        if (await db.Regularizations.AnyAsync(x => x.Status == RegularizationStatuses.Draft, ct))
            return new(BenefitOutcome.Overlap, Error: "Ya existe una propuesta de regularización en revisión.");
        var configuration = await db.Configurations.SingleOrDefaultAsync(ct);
        if (configuration is null) return new(BenefitOutcome.Invalid, Error: "La disciplina no tiene calendario de cuotas.");
        var now = DateTimeOffset.UtcNow;
        var regularization = new FeeRegularization { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, Status = RegularizationStatuses.Draft,
            CreatedBy = actor.ActorId, CreatedAt = now, Version = 1 };
        db.Regularizations.Add(regularization);
        var items = 0;
        foreach (var (rawMonth, enrollments) in months.OrderBy(x => x.Key))
        {
            var period = new DateOnly(rawMonth.Year, rawMonth.Month, 1);
            var existing = (await db.Fees.Where(x => x.Period == period).Select(x => x.EnrollmentId).ToListAsync(ct)).ToHashSet();
            var periodEnd = new DateTimeOffset(period.AddMonths(1).ToDateTime(TimeOnly.MinValue), TimeSpan.FromHours(-3)).ToUniversalTime();
            var policy = await db.LateChargePolicies.Where(x => x.CreatedAt < periodEnd).OrderByDescending(x => x.Number).FirstOrDefaultAsync(ct);
            foreach (var enrollment in enrollments.Where(x => !existing.Contains(x.EnrollmentId)).OrderBy(x => x.EnrollmentId))
            {
                var price = await db.CategoryPrices.Where(x => x.CategoryId == enrollment.CategoryId && x.EffectiveFrom <= period)
                    .OrderByDescending(x => x.EffectiveFrom).FirstOrDefaultAsync(ct);
                if (price is null) continue;
                var benefit = await db.Benefits.Where(x => x.EnrollmentId == enrollment.EnrollmentId && x.Status == BenefitStatuses.Active
                    && x.StartPeriod <= period && (x.EndPeriod == null || x.EndPeriod >= period)).SingleOrDefaultAsync(ct);
                var rule = benefit?.ScholarshipRuleVersionId is { } ruleId ? await db.ScholarshipRules.SingleAsync(x => x.Id == ruleId, ct) : null;
                var (kind, value) = BenefitCalculator.Resolve(benefit, rule);
                db.RegularizationItems.Add(new FeeRegularizationItem { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId,
                    RegularizationId = regularization.Id, EnrollmentId = enrollment.EnrollmentId, CategoryId = enrollment.CategoryId,
                    CategoryPriceVersionId = price.Id, Period = period, DueDate = BillingCalendar.DateInMonth(period.Year, period.Month, configuration.DueDay),
                    BaseAmount = price.Amount, Amount = BenefitCalculator.Apply(price.Amount, kind, value), Currency = price.Currency,
                    BenefitId = benefit?.Id, BenefitKind = benefit?.Kind, BenefitValue = value, ScholarshipRuleVersionId = rule?.Id,
                    LateChargePolicyVersionId = policy?.Id, Excluded = false, Version = 1 });
                items++;
            }
        }
        Audit(regularization, actor, "fee-regularization.prepared", null, new { Months = months.Keys.Order().ToList(), Items = items });
        await db.SaveChangesAsync(ct);
        return new(BenefitOutcome.Succeeded, regularization);
    }

    /// <summary>Revisión del administrador: excluye un jugador (p. ej. pago externo del período) o ajusta el vencimiento.</summary>
    public async Task<RegularizationResult> ReviewItemAsync(Guid itemId, DateOnly dueDate, bool excluded, string? reason, long expectedVersion,
        BillingActor actor, CancellationToken ct)
    {
        var item = await db.RegularizationItems.SingleOrDefaultAsync(x => x.Id == itemId, ct);
        if (item is null) return new(BenefitOutcome.NotFound);
        var regularization = await db.Regularizations.SingleAsync(x => x.Id == item.RegularizationId, ct);
        if (regularization.Status != RegularizationStatuses.Draft) return new(BenefitOutcome.NotReplaceable, Error: "La propuesta ya fue confirmada.");
        if (item.Version != expectedVersion) return new(BenefitOutcome.StaleVersion, CurrentVersion: item.Version);
        if (excluded && (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length is < 3 or > 500))
            return new(BenefitOutcome.Invalid, Error: "Excluir un jugador requiere un motivo de 3 a 500 caracteres.");
        if (dueDate < item.Period) return new(BenefitOutcome.Invalid, Error: "El vencimiento no puede ser anterior al período.");
        var previous = new { item.DueDate, item.Excluded, item.ExclusionReason };
        item.DueDate = dueDate; item.Excluded = excluded; item.ExclusionReason = excluded ? reason!.Trim() : null; item.Version++;
        Audit(regularization, actor, "fee-regularization.item-reviewed", previous, new { item.EnrollmentId, item.Period, item.DueDate, item.Excluded, item.ExclusionReason });
        await db.SaveChangesAsync(ct);
        return new(BenefitOutcome.Succeeded, regularization);
    }

    public async Task<RegularizationResult> ConfirmAsync(Guid regularizationId, long expectedVersion, BillingActor actor, CancellationToken ct)
    {
        var regularization = await db.Regularizations.SingleOrDefaultAsync(x => x.Id == regularizationId, ct);
        if (regularization is null) return new(BenefitOutcome.NotFound);
        if (regularization.Version != expectedVersion) return new(BenefitOutcome.StaleVersion, CurrentVersion: regularization.Version);
        if (regularization.Status != RegularizationStatuses.Draft) return new(BenefitOutcome.NotReplaceable, Error: "La propuesta ya fue confirmada.");
        var items = await db.RegularizationItems.Where(x => x.RegularizationId == regularizationId && !x.Excluded).ToListAsync(ct);
        var now = DateTimeOffset.UtcNow; var published = 0;
        foreach (var group in items.GroupBy(x => x.Period))
        {
            var run = await db.GenerationRuns.SingleOrDefaultAsync(x => x.Period == group.Key, ct);
            if (run is null)
            {
                run = new FeeGenerationRun { Id = Guid.NewGuid(), ClubId = regularization.ClubId, DisciplineId = regularization.DisciplineId, Period = group.Key,
                    Status = RegularizedRun, ScheduledAt = now, StartedAt = now, CompletedAt = now, GeneratedCount = 0 };
                db.GenerationRuns.Add(run);
            }
            var existing = (await db.Fees.Where(x => x.Period == group.Key).Select(x => x.EnrollmentId).ToListAsync(ct)).ToHashSet();
            foreach (var item in group.Where(x => !existing.Contains(x.EnrollmentId)))
            {
                var policy = item.LateChargePolicyVersionId is { } policyId ? await db.LateChargePolicies.SingleAsync(x => x.Id == policyId, ct) : null;
                var snapshot = LateChargePolicySnapshot.From(policy);
                var fee = new Fee { Id = Guid.NewGuid(), ClubId = item.ClubId, DisciplineId = item.DisciplineId, EnrollmentId = item.EnrollmentId,
                    CategoryId = item.CategoryId, CategoryPriceVersionId = item.CategoryPriceVersionId, GenerationRunId = run.Id, Period = item.Period,
                    DueDate = item.DueDate, BaseAmount = item.BaseAmount, Amount = item.Amount, Currency = item.Currency, Status = "Pending", CreatedAt = now,
                    BenefitId = item.BenefitId, BenefitKind = item.BenefitKind, BenefitValue = item.BenefitValue, ScholarshipRuleVersionId = item.ScholarshipRuleVersionId,
                    LateChargePolicyVersionId = policy?.Id, LateChargeEnabled = snapshot.Enabled, LateChargeGraceDays = snapshot.GraceDays,
                    LateChargeMode = snapshot.Mode, LateChargeFixedAmount = snapshot.FixedAmount, LateChargePercentage = snapshot.Percentage,
                    LateChargeTiers = policy?.Tiers, Version = 1 };
                db.Fees.Add(fee); item.FeeId = fee.Id; run.GeneratedCount++; published++;
            }
        }
        regularization.Status = RegularizationStatuses.Confirmed; regularization.ConfirmedBy = actor.ActorId; regularization.ConfirmedAt = now; regularization.Version++;
        Audit(regularization, actor, "fee-regularization.confirmed", new { Status = RegularizationStatuses.Draft }, new { regularization.Status, PublishedFees = published });
        await db.SaveChangesAsync(ct);
        return new(BenefitOutcome.Succeeded, regularization, PublishedFees: published);
    }

    private void Audit(FeeRegularization regularization, BillingActor actor, string action, object? previous, object values) =>
        db.AuditEvents.Add(new BillingAuditEvent { AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow, ClubId = regularization.ClubId,
            DisciplineId = regularization.DisciplineId, ActorId = actor.ActorId, ActorType = actor.ActorType, SessionId = actor.SessionId, Action = action,
            ResourceType = "FeeRegularization", ResourceId = regularization.Id.ToString(), Result = "succeeded",
            PreviousValues = previous is null ? null : JsonSerializer.Serialize(previous), NewValues = JsonSerializer.Serialize(values),
            CorrelationId = actor.CorrelationId, SchemaVersion = 1 });
}
