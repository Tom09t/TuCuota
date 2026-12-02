using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;

namespace TuCuota.Modules.Billing.Services;

public sealed record LateChargePolicyRequest(bool Enabled, int GraceDays, string? Mode, decimal? FixedAmount, decimal? Percentage,
    IReadOnlyList<LateChargeTier>? Tiers, int ExpectedNumber);

public sealed record LateChargePolicyResult(BenefitOutcome Outcome, LateChargePolicyVersion? Policy = null, string? Error = null, int? CurrentNumber = null);

/// <summary>Versiona la política de mora de una disciplina. Cada versión rige sólo para cuotas generadas después.</summary>
public sealed class LateChargePolicyService(BillingDbContext db)
{
    public async Task<LateChargePolicyResult> ChangeAsync(Guid clubId, Guid disciplineId, LateChargePolicyRequest request, BillingActor actor, CancellationToken ct)
    {
        var error = LateChargeCalculator.Validate(request.Enabled, request.GraceDays, request.Mode, request.FixedAmount, request.Percentage, request.Tiers);
        if (error is not null) return new(BenefitOutcome.Invalid, Error: error);
        var current = await db.LateChargePolicies.OrderByDescending(x => x.Number).FirstOrDefaultAsync(ct);
        var currentNumber = current?.Number ?? 0;
        if (currentNumber != request.ExpectedNumber) return new(BenefitOutcome.StaleVersion, CurrentNumber: currentNumber);
        var mode = request.Enabled ? request.Mode : null;
        var policy = new LateChargePolicyVersion { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, Number = currentNumber + 1,
            Enabled = request.Enabled, GraceDays = request.GraceDays, Mode = mode,
            FixedAmount = mode == LateChargeModes.Fixed ? request.FixedAmount : null,
            Percentage = mode == LateChargeModes.Percentage ? request.Percentage : null,
            Tiers = mode == LateChargeModes.Progressive ? LateChargeTiersJson.Serialize(request.Tiers) : null,
            CreatedBy = actor.ActorId, CreatedAt = DateTimeOffset.UtcNow };
        db.LateChargePolicies.Add(policy);
        db.AuditEvents.Add(new BillingAuditEvent { AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow, ClubId = clubId, DisciplineId = disciplineId,
            ActorId = actor.ActorId, ActorType = actor.ActorType, SessionId = actor.SessionId, Action = "late-charge-policy.version-created",
            ResourceType = "LateChargePolicyVersion", ResourceId = policy.Id.ToString(), Result = "succeeded",
            PreviousValues = current is null ? null : JsonSerializer.Serialize(Snapshot(current)), NewValues = JsonSerializer.Serialize(Snapshot(policy)),
            CorrelationId = actor.CorrelationId, SchemaVersion = 1 });
        await db.SaveChangesAsync(ct);
        return new(BenefitOutcome.Succeeded, policy);
    }

    private static object Snapshot(LateChargePolicyVersion x) => new { x.Number, x.Enabled, x.GraceDays, x.Mode, x.FixedAmount, x.Percentage, x.Tiers };
}
