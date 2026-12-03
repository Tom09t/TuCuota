using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;

namespace TuCuota.Modules.Billing.Services;

/// <summary>
/// Importe exigible de una cuota a la fecha de pago, con el recargo de su política histórica. Contrato público de Billing.
/// <c>TotalDue</c> = <c>FeeAmount</c> + <c>LateCharge</c>.
/// </summary>
public sealed record SettleableFee(Guid FeeId, Guid EnrollmentId, DateOnly Period, DateOnly DueDate, decimal FeeAmount, decimal LateCharge,
    decimal TotalDue, string Currency, long Version);

public sealed record FeeSettlementActor(string ActorId, string ActorType, string? SessionId, string CorrelationId);

public enum FeeSettlementFailure
{
    None,
    FeeNotFound,
    FeeNotPending,
}

public sealed record FeeSettlementLock(FeeSettlementFailure Failure, IReadOnlyList<SettleableFee> Fees)
{
    public bool Succeeded => Failure == FeeSettlementFailure.None;
    public decimal Total => Fees.Sum(x => x.TotalDue);
}

/// <summary>
/// Único punto donde cambia el estado exigible de una cuota por un pago (ADR-0006, ADR-0010).
/// Debe ejecutarse dentro de una transacción ya abierta y con el ámbito de club y disciplina configurado.
/// </summary>
public sealed class FeeSettlementService(BillingDbContext db)
{
    /// <summary>
    /// Bloquea las cuotas seleccionadas, verifica que todas estén pendientes dentro del ámbito vigente y calcula el importe
    /// completo exigible a <paramref name="asOf"/> con el mismo cálculo que la consulta de importes (LateChargeCalculator).
    /// </summary>
    public async Task<FeeSettlementLock> LockPendingAsync(IReadOnlyCollection<Guid> feeIds, DateOnly asOf, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Fee settlement requires an open transaction.");
        var ids = feeIds.Distinct().OrderBy(x => x).ToArray();
        var fees = await db.Fees.FromSqlInterpolated($"SELECT * FROM billing.fees WHERE \"Id\" = ANY({ids}) ORDER BY \"Id\" FOR UPDATE")
            .AsNoTracking().ToListAsync(cancellationToken);
        if (fees.Count != ids.Length) return new(FeeSettlementFailure.FeeNotFound, []);
        if (fees.Any(x => x.Status != FeeStatuses.Pending)) return new(FeeSettlementFailure.FeeNotPending, []);
        return new(FeeSettlementFailure.None, fees.OrderBy(x => x.Period).ThenBy(x => x.Id)
            .Select(x =>
            {
                var due = LateChargeCalculator.Calculate(x.DueDate, x.Amount, LateChargePolicySnapshot.From(x), asOf);
                return new SettleableFee(x.Id, x.EnrollmentId, x.Period, x.DueDate, due.FeeAmount, due.LateCharge, due.TotalDue, x.Currency, x.Version);
            }).ToList());
    }

    /// <summary>Marca como pagadas exactamente las cuotas indicadas, previamente bloqueadas, y audita cada transición.</summary>
    public async Task SettleAsync(IReadOnlyList<SettleableFee> locked, Guid settlementId, string origin, DateTimeOffset settledAt,
        FeeSettlementActor actor, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Fee settlement requires an open transaction.");
        var byId = locked.ToDictionary(x => x.FeeId);
        var ids = byId.Keys.ToArray();
        var fees = await db.Fees.Where(x => ids.Contains(x.Id)).ToListAsync(cancellationToken);
        if (fees.Count != ids.Length || fees.Any(x => x.Status != FeeStatuses.Pending || x.Version != byId[x.Id].Version))
            throw new InvalidOperationException("Only locked pending fees can be settled.");
        foreach (var fee in fees)
        {
            var due = byId[fee.Id];
            fee.Status = FeeStatuses.Paid; fee.SettledAt = settledAt; fee.SettlementId = settlementId; fee.SettlementOrigin = origin; fee.Version++;
            db.AuditEvents.Add(new BillingAuditEvent
            {
                AuditId = Guid.NewGuid(), OccurredAt = settledAt, ClubId = fee.ClubId, DisciplineId = fee.DisciplineId,
                ActorId = actor.ActorId, ActorType = actor.ActorType, SessionId = actor.SessionId, Action = "fee.settled",
                ResourceType = "Fee", ResourceId = fee.Id.ToString(), Result = "succeeded",
                PreviousValues = JsonSerializer.Serialize(new { Status = FeeStatuses.Pending }),
                NewValues = JsonSerializer.Serialize(new { fee.Status, SettlementId = settlementId, SettlementOrigin = origin, due.FeeAmount, due.LateCharge, due.TotalDue, fee.Version }),
                CorrelationId = actor.CorrelationId, SchemaVersion = 1,
            });
        }
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Reversión controlada (D4): devuelve a pendiente cada cuota cancelada por <paramref name="settlementId"/>. Bloquea las cuotas,
    /// exige que sigan pagadas por esa misma liquidación y declara la reversión a la base, cuyo trigger sólo admite este cambio.
    /// </summary>
    /// <returns><c>false</c> si alguna cuota ya no está pagada por esa liquidación.</returns>
    public async Task<bool> ReverseAsync(IReadOnlyCollection<Guid> feeIds, Guid settlementId, string reason, DateTimeOffset reversedAt,
        FeeSettlementActor actor, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Fee settlement reversal requires an open transaction.");
        var ids = feeIds.Distinct().OrderBy(x => x).ToArray();
        var fees = await db.Fees.FromSqlInterpolated($"SELECT * FROM billing.fees WHERE \"Id\" = ANY({ids}) ORDER BY \"Id\" FOR UPDATE")
            .ToListAsync(cancellationToken);
        if (fees.Count != ids.Length || fees.Any(x => x.Status != FeeStatuses.Paid || x.SettlementId != settlementId)) return false;
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.fee_reversal', {settlementId.ToString()}, true)", cancellationToken);
        foreach (var fee in fees)
        {
            var previous = new { fee.Status, fee.SettledAt, fee.SettlementId, fee.SettlementOrigin, fee.Version };
            fee.Status = FeeStatuses.Pending; fee.SettledAt = null; fee.SettlementId = null; fee.SettlementOrigin = null; fee.Version++;
            db.AuditEvents.Add(new BillingAuditEvent
            {
                AuditId = Guid.NewGuid(), OccurredAt = reversedAt, ClubId = fee.ClubId, DisciplineId = fee.DisciplineId,
                ActorId = actor.ActorId, ActorType = actor.ActorType, SessionId = actor.SessionId, Action = "fee.settlement.reversed",
                ResourceType = "Fee", ResourceId = fee.Id.ToString(), Result = "succeeded",
                PreviousValues = JsonSerializer.Serialize(previous),
                NewValues = JsonSerializer.Serialize(new { fee.Status, fee.Version, ReversedSettlementId = settlementId, Reason = reason }),
                CorrelationId = actor.CorrelationId, SchemaVersion = 1,
            });
        }
        await db.SaveChangesAsync(cancellationToken);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.fee_reversal', {string.Empty}, true)", cancellationToken);
        return true;
    }
}
