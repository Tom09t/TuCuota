using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;

namespace TuCuota.Modules.Billing.Services;

public sealed record BillingActor(string ActorId, string ActorType, string? SessionId, string CorrelationId);

public sealed record BenefitRequest(Guid EnrollmentId, string Kind, decimal? Value, Guid? ScholarshipTypeId, DateOnly StartPeriod, DateOnly? EndPeriod);

public enum BenefitOutcome { Succeeded, Invalid, NotFound, Overlap, StaleVersion, ConfirmationRequired, NotReplaceable, InUse }

public sealed record BenefitResult(BenefitOutcome Outcome, EnrollmentBenefit? Benefit = null, EnrollmentBenefit? Conflicting = null,
    string? Error = null, FeeAmountAdjustment? Adjustment = null, long? CurrentVersion = null);

public sealed record ScholarshipResult(BenefitOutcome Outcome, ScholarshipType? Type = null, ScholarshipRuleVersion? Rule = null,
    string? Error = null, int UpdatedBeneficiaries = 0, long? CurrentVersion = null);

/// <summary>
/// Reglas de beneficios de SPEC-003. Las operaciones asumen una transacción abierta con el ámbito RLS de la disciplina.
/// <paramref name="today"/> es la fecha civil de la disciplina (America/Argentina/Buenos_Aires).
/// </summary>
public sealed class BenefitService(BillingDbContext db)
{
    public static DateOnly Month(DateOnly date) => new(date.Year, date.Month, 1);

    public async Task<ScholarshipResult> CreateScholarshipTypeAsync(Guid clubId, Guid disciplineId, string name, string kind, decimal value,
        BillingActor actor, CancellationToken ct)
    {
        var error = ValidateName(name) ?? ValidateRule(kind, value);
        if (error is not null) return new(BenefitOutcome.Invalid, Error: error);
        var normalized = name.Trim();
        if (await db.ScholarshipTypes.AnyAsync(x => x.Name == normalized, ct)) return new(BenefitOutcome.Overlap, Error: "Ya existe una beca con ese nombre.");
        var now = DateTimeOffset.UtcNow; var typeId = Guid.NewGuid();
        var rule = new ScholarshipRuleVersion { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, ScholarshipTypeId = typeId, Number = 1,
            Kind = kind, Value = value, ChangeScope = ScholarshipChangeScopes.NewAssignmentsOnly, CreatedBy = actor.ActorId, CreatedAt = now };
        var type = new ScholarshipType { Id = typeId, ClubId = clubId, DisciplineId = disciplineId, Name = normalized, IsActive = true,
            CurrentRuleVersionId = rule.Id, Version = 1, CreatedAt = now, UpdatedAt = now };
        db.ScholarshipTypes.Add(type); db.ScholarshipRules.Add(rule);
        Audit(clubId, disciplineId, actor, "scholarship-type.created", "ScholarshipType", type.Id, null, new { type.Name, rule.Kind, rule.Value, rule.Number });
        await db.SaveChangesAsync(ct);
        return new(BenefitOutcome.Succeeded, type, rule);
    }

    public async Task<ScholarshipResult> ChangeScholarshipRulesAsync(Guid typeId, string kind, decimal value, string scope, long expectedVersion,
        BillingActor actor, CancellationToken ct)
    {
        var error = ValidateRule(kind, value);
        if (error is null && scope is not (ScholarshipChangeScopes.CurrentBeneficiaries or ScholarshipChangeScopes.NewAssignmentsOnly))
            error = "Debe elegirse el alcance del cambio: CurrentBeneficiaries o NewAssignmentsOnly.";
        if (error is not null) return new(BenefitOutcome.Invalid, Error: error);
        var type = await db.ScholarshipTypes.SingleOrDefaultAsync(x => x.Id == typeId, ct);
        if (type is null) return new(BenefitOutcome.NotFound);
        if (type.Version != expectedVersion) return new(BenefitOutcome.StaleVersion, CurrentVersion: type.Version);
        var previous = await db.ScholarshipRules.SingleAsync(x => x.Id == type.CurrentRuleVersionId, ct);
        var now = DateTimeOffset.UtcNow;
        var rule = new ScholarshipRuleVersion { Id = Guid.NewGuid(), ClubId = type.ClubId, DisciplineId = type.DisciplineId, ScholarshipTypeId = type.Id,
            Number = previous.Number + 1, Kind = kind, Value = value, ChangeScope = scope, CreatedBy = actor.ActorId, CreatedAt = now };
        db.ScholarshipRules.Add(rule);
        type.CurrentRuleVersionId = rule.Id; type.Version++; type.UpdatedAt = now;
        var updated = 0;
        if (scope == ScholarshipChangeScopes.CurrentBeneficiaries)
        {
            // Las cuotas ya generadas conservan su snapshot; sólo las próximas cuotas de los beneficiarios actuales usan la nueva versión.
            var beneficiaries = await db.Benefits.Where(x => x.ScholarshipTypeId == type.Id && x.Status == BenefitStatuses.Active).ToListAsync(ct);
            foreach (var benefit in beneficiaries)
            {
                benefit.ScholarshipRuleVersionId = rule.Id; benefit.Version++; benefit.UpdatedAt = now; updated++;
            }
        }
        Audit(type.ClubId, type.DisciplineId, actor, "scholarship-type.rules-changed", "ScholarshipType", type.Id,
            new { previous.Kind, previous.Value, previous.Number }, new { rule.Kind, rule.Value, rule.Number, rule.ChangeScope, UpdatedBeneficiaries = updated });
        await db.SaveChangesAsync(ct);
        return new(BenefitOutcome.Succeeded, type, rule, UpdatedBeneficiaries: updated);
    }

    public async Task<ScholarshipResult> SetScholarshipTypeStatusAsync(Guid typeId, bool isActive, long expectedVersion, DateOnly today,
        BillingActor actor, CancellationToken ct)
    {
        var type = await db.ScholarshipTypes.SingleOrDefaultAsync(x => x.Id == typeId, ct);
        if (type is null) return new(BenefitOutcome.NotFound);
        if (type.Version != expectedVersion) return new(BenefitOutcome.StaleVersion, CurrentVersion: type.Version);
        var month = Month(today);
        if (!isActive && await db.Benefits.AnyAsync(x => x.ScholarshipTypeId == typeId && x.Status == BenefitStatuses.Active
                && (x.EndPeriod == null || x.EndPeriod >= month), ct))
            return new(BenefitOutcome.InUse, Error: "La beca tiene asignaciones vigentes o futuras.");
        var previous = type.IsActive; type.IsActive = isActive; type.Version++; type.UpdatedAt = DateTimeOffset.UtcNow;
        Audit(type.ClubId, type.DisciplineId, actor, isActive ? "scholarship-type.activated" : "scholarship-type.deactivated", "ScholarshipType", type.Id,
            new { IsActive = previous }, new { type.IsActive });
        await db.SaveChangesAsync(ct);
        return new(BenefitOutcome.Succeeded, type);
    }

    public async Task<BenefitResult> AssignAsync(Guid clubId, Guid disciplineId, BenefitRequest request, DateOnly today, BillingActor actor, CancellationToken ct)
    {
        await LockEnrollment(request.EnrollmentId, ct);
        var (prepared, failure) = await PrepareAsync(clubId, disciplineId, request, today, null, actor, ct);
        if (failure is not null) return failure;
        var overlaps = await OverlappingAsync(request.EnrollmentId, prepared!.StartPeriod, prepared.EndPeriod, null, ct);
        if (overlaps.Count > 0) return new(BenefitOutcome.Overlap, Conflicting: overlaps[0], Error: "La inscripción ya tiene un beneficio para ese período. Puede reemplazarse con confirmación.");
        db.Benefits.Add(prepared);
        Audit(clubId, disciplineId, actor, "benefit.assigned", "EnrollmentBenefit", prepared.Id, null, Snapshot(prepared));
        var adjustment = await RecalculateCurrentFeeAsync(prepared.EnrollmentId, today, actor, "benefit.assigned", ct);
        await db.SaveChangesAsync(ct);
        return new(BenefitOutcome.Succeeded, prepared, Adjustment: adjustment);
    }

    public async Task<BenefitResult> ReplaceAsync(Guid clubId, Guid disciplineId, Guid existingId, BenefitRequest request, bool confirmed, long expectedVersion,
        DateOnly today, BillingActor actor, CancellationToken ct)
    {
        await LockEnrollment(request.EnrollmentId, ct);
        var existing = await db.Benefits.SingleOrDefaultAsync(x => x.Id == existingId && x.EnrollmentId == request.EnrollmentId, ct);
        if (existing is null || existing.Status != BenefitStatuses.Active) return new(BenefitOutcome.NotFound);
        if (existing.Version != expectedVersion) return new(BenefitOutcome.StaleVersion, CurrentVersion: existing.Version);
        var (prepared, failure) = await PrepareAsync(clubId, disciplineId, request, today, existing.Id, actor, ct);
        if (failure is not null) return failure;
        var overlaps = await OverlappingAsync(request.EnrollmentId, prepared!.StartPeriod, prepared.EndPeriod, null, ct);
        if (overlaps.Count != 1 || overlaps[0].Id != existing.Id)
            return new(BenefitOutcome.NotReplaceable, Conflicting: overlaps.FirstOrDefault(x => x.Id != existing.Id) ?? existing,
                Error: "El nuevo beneficio debe superponerse únicamente con el beneficio a reemplazar.");
        if (!confirmed) return new(BenefitOutcome.ConfirmationRequired, Conflicting: existing, Error: "El reemplazo requiere confirmación explícita.");
        var previous = Snapshot(existing); var now = DateTimeOffset.UtcNow;
        if (existing.StartPeriod >= prepared.StartPeriod) existing.Status = BenefitStatuses.Cancelled;
        else existing.EndPeriod = prepared.StartPeriod.AddMonths(-1);
        existing.ReplacedByBenefitId = prepared.Id; existing.Version++; existing.UpdatedAt = now;
        db.Benefits.Add(prepared);
        Audit(clubId, disciplineId, actor, "benefit.replaced", "EnrollmentBenefit", existing.Id, previous, Snapshot(existing));
        Audit(clubId, disciplineId, actor, "benefit.assigned", "EnrollmentBenefit", prepared.Id, null, Snapshot(prepared));
        await db.SaveChangesAsync(ct);
        var adjustment = await RecalculateCurrentFeeAsync(prepared.EnrollmentId, today, actor, "benefit.replaced", ct);
        await db.SaveChangesAsync(ct);
        return new(BenefitOutcome.Succeeded, prepared, existing, Adjustment: adjustment);
    }

    public async Task<BenefitResult> EndAsync(Guid benefitId, DateOnly endPeriod, long expectedVersion, DateOnly today, BillingActor actor, CancellationToken ct)
    {
        var benefit = await db.Benefits.SingleOrDefaultAsync(x => x.Id == benefitId, ct);
        if (benefit is null || benefit.Status != BenefitStatuses.Active) return new(BenefitOutcome.NotFound);
        if (benefit.Version != expectedVersion) return new(BenefitOutcome.StaleVersion, CurrentVersion: benefit.Version);
        var end = Month(endPeriod);
        // Finalizar no modifica cuotas ya generadas: el último mes no puede ser anterior al mes actual ni al inicio.
        if (end != endPeriod || end < Month(today) || end < benefit.StartPeriod || (benefit.EndPeriod is { } current && end > current))
            return new(BenefitOutcome.Invalid, Error: "El último mes debe ser un primer día de mes, no anterior al mes actual ni al inicio, y no puede extender la vigencia.");
        var previous = Snapshot(benefit); benefit.EndPeriod = end; benefit.Version++; benefit.UpdatedAt = DateTimeOffset.UtcNow;
        Audit(benefit.ClubId, benefit.DisciplineId, actor, "benefit.ended", "EnrollmentBenefit", benefit.Id, previous, Snapshot(benefit));
        await db.SaveChangesAsync(ct);
        return new(BenefitOutcome.Succeeded, benefit);
    }

    private async Task<(EnrollmentBenefit?, BenefitResult?)> PrepareAsync(Guid clubId, Guid disciplineId, BenefitRequest request, DateOnly today,
        Guid? replaces, BillingActor actor, CancellationToken ct)
    {
        if (Month(request.StartPeriod) != request.StartPeriod || (request.EndPeriod is { } e && Month(e) != e))
            return (null, new(BenefitOutcome.Invalid, Error: "Los períodos deben indicarse con el primer día del mes."));
        if (request.StartPeriod < Month(today))
            return (null, new(BenefitOutcome.Invalid, Error: "Un beneficio no puede comenzar en un mes anterior al actual."));
        if (request.EndPeriod is { } end && end < request.StartPeriod)
            return (null, new(BenefitOutcome.Invalid, Error: "La finalización no puede ser anterior al inicio."));
        Guid? ruleId = null; decimal? value = request.Value;
        switch (request.Kind)
        {
            case BenefitKinds.FixedAmount:
                if (value is not { } amount || amount < 0 || !BillingMoney.HasAtMostTwoDecimals(amount) || request.ScholarshipTypeId is not null)
                    return (null, new(BenefitOutcome.Invalid, Error: "El importe fijo debe ser no negativo y tener como máximo dos decimales."));
                break;
            case BenefitKinds.Percentage:
                if (value is not { } percentage || !BillingMoney.ValidPercentage(percentage) || request.ScholarshipTypeId is not null)
                    return (null, new(BenefitOutcome.Invalid, Error: "El descuento debe ser mayor que 0 y como máximo 100."));
                break;
            case BenefitKinds.Scholarship:
                if (request.ScholarshipTypeId is not { } typeId || value is not null)
                    return (null, new(BenefitOutcome.Invalid, Error: "La beca requiere un tipo de beca y no admite valor manual."));
                var type = await db.ScholarshipTypes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == typeId && x.IsActive, ct);
                if (type is null) return (null, new(BenefitOutcome.NotFound, Error: "El tipo de beca no existe o está inactivo en esta disciplina."));
                ruleId = type.CurrentRuleVersionId;
                break;
            default:
                return (null, new(BenefitOutcome.Invalid, Error: "La modalidad debe ser FixedAmount, Percentage o Scholarship."));
        }
        var now = DateTimeOffset.UtcNow;
        return (new EnrollmentBenefit { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, EnrollmentId = request.EnrollmentId,
            Kind = request.Kind, Value = value, ScholarshipTypeId = request.ScholarshipTypeId, ScholarshipRuleVersionId = ruleId,
            StartPeriod = request.StartPeriod, EndPeriod = request.EndPeriod, Status = BenefitStatuses.Active, ReplacesBenefitId = replaces,
            CreatedBy = actor.ActorId, CreatedAt = now, UpdatedAt = now, Version = 1 }, null);
    }

    private Task<List<EnrollmentBenefit>> OverlappingAsync(Guid enrollmentId, DateOnly start, DateOnly? end, Guid? except, CancellationToken ct) =>
        db.Benefits.Where(x => x.EnrollmentId == enrollmentId && x.Status == BenefitStatuses.Active && x.Id != except
                && (x.EndPeriod == null || x.EndPeriod >= start) && (end == null || x.StartPeriod <= end))
            .OrderBy(x => x.StartPeriod).ToListAsync(ct);

    /// <summary>
    /// Recalcula únicamente la cuota impaga del mes actual cuando el beneficio vigente para ese mes cambió.
    /// Conserva vencimiento, gracia y política histórica; el recargo porcentual se recalcula sobre el nuevo importe.
    /// </summary>
    private async Task<FeeAmountAdjustment?> RecalculateCurrentFeeAsync(Guid enrollmentId, DateOnly today, BillingActor actor, string reason, CancellationToken ct)
    {
        var month = Month(today);
        var fee = await db.Fees.SingleOrDefaultAsync(x => x.EnrollmentId == enrollmentId && x.Period == month, ct);
        if (fee is null || fee.Status != "Pending") return null;
        var benefit = db.Benefits.Local.Where(x => x.EnrollmentId == enrollmentId && x.AppliesTo(month)).SingleOrDefault()
            ?? await db.Benefits.Where(x => x.EnrollmentId == enrollmentId && x.Status == BenefitStatuses.Active && x.StartPeriod <= month
                && (x.EndPeriod == null || x.EndPeriod >= month)).SingleOrDefaultAsync(ct);
        if (benefit is not null && !benefit.AppliesTo(month)) benefit = null;
        if (benefit?.Id == fee.BenefitId) return null;
        var rule = benefit?.ScholarshipRuleVersionId is { } ruleId ? await db.ScholarshipRules.SingleAsync(x => x.Id == ruleId, ct) : null;
        var (kind, value) = BenefitCalculator.Resolve(benefit, rule);
        var policy = LateChargePolicySnapshot.From(fee);
        var before = LateChargeCalculator.Calculate(fee.DueDate, fee.Amount, policy, today);
        var newAmount = BenefitCalculator.Apply(fee.BaseAmount, kind, value);
        var after = LateChargeCalculator.Calculate(fee.DueDate, newAmount, policy, today);
        var adjustment = new FeeAmountAdjustment { Id = Guid.NewGuid(), ClubId = fee.ClubId, DisciplineId = fee.DisciplineId, FeeId = fee.Id,
            PreviousBenefitId = fee.BenefitId, BenefitId = benefit?.Id, PreviousAmount = fee.Amount, NewAmount = newAmount,
            PreviousLateCharge = before.LateCharge, NewLateCharge = after.LateCharge, Reason = reason, ChangedBy = actor.ActorId, ChangedAt = DateTimeOffset.UtcNow };
        var previous = new { fee.Amount, fee.BenefitId, fee.BenefitKind, fee.BenefitValue, LateCharge = before.LateCharge };
        fee.Amount = newAmount; fee.BenefitId = benefit?.Id; fee.BenefitKind = benefit?.Kind; fee.BenefitValue = value;
        fee.ScholarshipRuleVersionId = rule?.Id; fee.Version++;
        db.FeeAdjustments.Add(adjustment);
        Audit(fee.ClubId, fee.DisciplineId, actor, "fee.recalculated", "Fee", fee.Id, previous,
            new { fee.Amount, fee.BenefitId, fee.BenefitKind, fee.BenefitValue, LateCharge = after.LateCharge, fee.DueDate, Reason = reason });
        return adjustment;
    }

    private Task<int> LockEnrollment(Guid enrollmentId, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"benefit:" + enrollmentId}, 0))", ct);

    private static string? ValidateName(string? name) =>
        string.IsNullOrWhiteSpace(name) || name.Trim().Length is < 2 or > 120 ? "El nombre debe tener entre 2 y 120 caracteres." : null;

    private static string? ValidateRule(string kind, decimal value) => kind switch
    {
        ScholarshipRuleKinds.Percentage => BillingMoney.ValidPercentage(value) ? null : "El porcentaje debe ser mayor que 0 y como máximo 100.",
        ScholarshipRuleKinds.FixedAmount => value >= 0 && BillingMoney.HasAtMostTwoDecimals(value) ? null : "El importe debe ser no negativo y tener como máximo dos decimales.",
        _ => "La regla debe ser Percentage o FixedAmount.",
    };

    private static object Snapshot(EnrollmentBenefit x) => new { x.EnrollmentId, x.Kind, x.Value, x.ScholarshipTypeId, x.ScholarshipRuleVersionId,
        x.StartPeriod, x.EndPeriod, x.Status, x.ReplacesBenefitId, x.ReplacedByBenefitId, x.Version };

    private void Audit(Guid clubId, Guid disciplineId, BillingActor actor, string action, string resourceType, Guid resourceId, object? previous, object values) =>
        db.AuditEvents.Add(new BillingAuditEvent { AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow, ClubId = clubId, DisciplineId = disciplineId,
            ActorId = actor.ActorId, ActorType = actor.ActorType, SessionId = actor.SessionId, Action = action, ResourceType = resourceType,
            ResourceId = resourceId.ToString(), Result = "succeeded", PreviousValues = previous is null ? null : JsonSerializer.Serialize(previous),
            NewValues = JsonSerializer.Serialize(values), CorrelationId = actor.CorrelationId, SchemaVersion = 1 });
}
