using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TuCuota.Modules.Commercial.Domain;
using TuCuota.Modules.Commercial.Persistence;

namespace TuCuota.Modules.Commercial.Services;

/// <summary>
/// Conteo comercial, cierre mensual, liquidaciones, revisión y suspensión (SPEC-005 y SPEC-006).
/// Parámetros aprobados el 2026-12-02: vencimiento a 10 días corridos desde la aprobación, condonación total en estado
/// <c>Forgiven</c>, cierre el día 1 a las 03:00 de Buenos Aires con las condiciones vigentes al calcular.
/// </summary>
public sealed record PaidFee(Guid DisciplineId, decimal Amount);

/// <summary>Cuotas pagadas en un mes calendario de Buenos Aires, por cualquier medio; las provee el módulo de cuotas.</summary>
public delegate Task<IReadOnlyList<PaidFee>> PaidFeesSource(DateOnly month, CancellationToken ct);

public sealed class SettlementService(CommercialDbContext db)
{
    public const int SettlementDueDays = 10;
    public const string SettlementOverdueAlert = "SettlementOverdue";
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    /// <summary>Responsable contractual de una disciplina: su contrato independiente o, si no tiene, el del club.</summary>
    public async Task<CommercialContract?> ResponsibleContractAsync(Guid disciplineId, CancellationToken ct) =>
        await db.Contracts.SingleOrDefaultAsync(x => x.DisciplineId == disciplineId, ct)
        ?? await db.Contracts.SingleOrDefaultAsync(x => x.DisciplineId == null, ct);

    /// <summary>
    /// Punto de entrada interno para la pasarela (R6): cada cuota cancelada cuenta una vez, en el mes de confirmación.
    /// Pagos externos, pendientes, rechazados o cancelados nunca invocan este método.
    /// </summary>
    public async Task<bool> RecordGatewayPaymentAsync(Guid clubId, Guid feeDisciplineId, Guid feeId, string gatewayOperationId,
        DateTimeOffset confirmedAt, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({"counted:" + feeId}, 0))", ct);
        if (await db.CountedPayments.AnyAsync(x => x.FeeId == feeId, ct)) return false;
        var contract = await ResponsibleContractAsync(feeDisciplineId, ct);
        if (contract is null) return false;
        var local = TimeZoneInfo.ConvertTime(confirmedAt, Zone);
        db.CountedPayments.Add(new CountedPayment { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = contract.DisciplineId, ContractId = contract.Id,
            FeeId = feeId, FeeDisciplineId = feeDisciplineId, GatewayOperationId = gatewayOperationId, ConfirmedAt = confirmedAt,
            Month = new DateOnly(local.Year, local.Month, 1), RecordedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// Cierra cada contrato del club para el mes anterior a <paramref name="today"/>; es idempotente.
    /// <paramref name="paidFees"/> entrega las cuotas pagadas del mes por cualquier medio (Billing es dueño de ese dato).
    /// </summary>
    public async Task<int> CloseDueMonthsAsync(DateOnly today, PaidFeesSource paidFees, CancellationToken ct)
    {
        var month = ContractService.Month(today).AddMonths(-1); var closed = 0;
        var contracts = await db.Contracts.ToListAsync(ct);
        if (contracts.Count == 0) return 0;
        var fees = await paidFees(month, ct);
        // Una disciplina con contrato propio responde sola; el resto cuenta para el contrato del club.
        var independent = contracts.Where(x => x.DisciplineId is not null).Select(x => x.DisciplineId!.Value).ToHashSet();
        foreach (var contract in contracts)
        {
            var scoped = contract.DisciplineId is Guid disciplineId
                ? fees.Where(x => x.DisciplineId == disciplineId).ToList()
                : fees.Where(x => !independent.Contains(x.DisciplineId)).ToList();
            if (await CloseMonthAsync(contract, month, scoped, ct) is not null) closed++;
        }
        return closed;
    }

    /// <summary>
    /// Cálculo aprobado el 2026-12-04. Exigidos = ⌈total pagado del mes × porcentaje⌉; faltantes = exigidos − pagos por plataforma;
    /// cargo = faltantes × cuota promedio pagada del mes × tasa. Ej.: 100 pagadas, 80% ⇒ 80 por plataforma; con 75 faltan 5.
    /// </summary>
    public async Task<MonthlyClosure?> CloseMonthAsync(CommercialContract contract, DateOnly month, IReadOnlyCollection<PaidFee> paidFees, CancellationToken ct)
    {
        month = ContractService.Month(month);
        if (await db.Closures.AnyAsync(x => x.ContractId == contract.Id && x.Month == month, ct)) return null;
        var contracts = new ContractService(db);
        var version = await contracts.VersionForMonthAsync(contract.Id, month, ct);
        if (version is null) return null;
        var counted = await db.CountedPayments.CountAsync(x => x.ContractId == contract.Id && x.Month == month, ct);
        var exempt = await contracts.IsGraceExemptAsync(contract, month, ct);
        var calculation = Calculate(counted, paidFees, version.MinimumPercentage, version.PenaltyRate);
        var charge = exempt ? 0m : calculation.Charge;
        var now = DateTimeOffset.UtcNow; var closureId = Guid.NewGuid();
        Settlement? settlement = null;
        if (charge > 0)
        {
            settlement = new Settlement { Id = Guid.NewGuid(), ClubId = contract.ClubId, DisciplineId = contract.DisciplineId, ContractId = contract.Id,
                ClosureId = closureId, Month = month, ResponsibleName = contract.ResponsibleName, OriginalAmount = charge,
                Status = SettlementStatuses.PendingApproval, CreatedAt = now, Version = 1 };
            db.Settlements.Add(settlement);
        }
        var closure = new MonthlyClosure { Id = closureId, ClubId = contract.ClubId, DisciplineId = contract.DisciplineId, ContractId = contract.Id,
            ContractVersionId = version.Id, Month = month, CountedPayments = counted, TotalPaidFees = calculation.Total,
            MinimumPercentage = version.MinimumPercentage, MinimumPayments = calculation.Required, MissingPayments = calculation.Missing,
            AverageFeeAmount = calculation.Average, PenaltyRate = version.PenaltyRate, GraceExempt = exempt, Charge = charge,
            SettlementId = settlement?.Id, ClosedAt = now };
        db.Closures.Add(closure);
        Audit(contract.ClubId, contract.DisciplineId, "worker", "System", "commercial.month-closed", "MonthlyClosure", closure.Id, null,
            new { closure.Month, closure.CountedPayments, closure.TotalPaidFees, closure.MinimumPercentage, closure.MinimumPayments, closure.MissingPayments,
                closure.AverageFeeAmount, closure.PenaltyRate, closure.GraceExempt, closure.Charge, closure.SettlementId }, null);
        await db.SaveChangesAsync(ct);
        return closure;
    }

    public sealed record MinimumCalculation(int Total, int Required, int Missing, decimal Average, decimal Charge);

    /// <summary>Cálculo puro del mínimo y del cargo; el total nunca es menor que los pagos por plataforma ya contados.</summary>
    public static MinimumCalculation Calculate(int counted, IReadOnlyCollection<PaidFee> paidFees, decimal minimumPercentage, decimal penaltyRate)
    {
        var total = Math.Max(paidFees.Count, counted);
        var required = (int)Math.Ceiling(total * minimumPercentage / 100m);
        var missing = Math.Max(0, required - counted);
        var average = paidFees.Count == 0 ? 0m : decimal.Round(paidFees.Sum(x => x.Amount) / paidFees.Count, 2, MidpointRounding.AwayFromZero);
        var charge = decimal.Round(missing * average * penaltyRate / 100m, 2, MidpointRounding.AwayFromZero);
        return new MinimumCalculation(total, required, missing, average, charge);
    }

    /// <summary>Aprobación, ajuste parcial o condonación total; ajuste y condonación exigen justificación (SPEC-006).</summary>
    public async Task<CommercialResult<Settlement>> DecideAsync(Guid settlementId, string decision, decimal? finalAmount, string? justification,
        long expectedVersion, DateOnly today, CommercialActor actor, CancellationToken ct)
    {
        var settlement = await db.Settlements.SingleOrDefaultAsync(x => x.Id == settlementId, ct);
        if (settlement is null) return new(CommercialOutcome.NotFound);
        if (settlement.Version != expectedVersion) return new(CommercialOutcome.StaleVersion, CurrentVersion: settlement.Version);
        if (settlement.Status != SettlementStatuses.PendingApproval) return new(CommercialOutcome.NotAllowed, Error: "La liquidación ya fue revisada.");
        var reason = justification?.Trim();
        var needsReason = decision is SettlementDecisions.Adjusted or SettlementDecisions.Forgiven;
        if (needsReason && (string.IsNullOrEmpty(reason) || reason.Length is < 3 or > 1000))
            return new(CommercialOutcome.Invalid, Error: "El ajuste o la condonación requieren una justificación de 3 a 1000 caracteres.");
        decimal final;
        switch (decision)
        {
            case SettlementDecisions.Approved: final = settlement.OriginalAmount; break;
            case SettlementDecisions.Forgiven: final = 0m; break;
            case SettlementDecisions.Adjusted:
                if (finalAmount is not { } amount || amount <= 0 || amount == settlement.OriginalAmount || decimal.Round(amount, 2, MidpointRounding.AwayFromZero) != amount)
                    return new(CommercialOutcome.Invalid, Error: "El importe ajustado debe ser positivo, distinto del calculado y con hasta dos decimales.");
                final = amount; break;
            default: return new(CommercialOutcome.Invalid, Error: "La decisión debe ser Approved, Adjusted o Forgiven.");
        }
        var previous = new { settlement.Status, settlement.FinalAmount };
        settlement.Decision = decision; settlement.FinalAmount = final; settlement.Justification = reason;
        settlement.DecidedBy = actor.ActorId; settlement.DecidedAt = DateTimeOffset.UtcNow;
        settlement.Status = decision == SettlementDecisions.Forgiven ? SettlementStatuses.Forgiven : SettlementStatuses.Pending;
        settlement.DueDate = decision == SettlementDecisions.Forgiven ? null : today.AddDays(SettlementDueDays);
        settlement.Version++;
        Audit(settlement.ClubId, settlement.DisciplineId, actor.ActorId, actor.ActorType, "settlement.decided", "Settlement", settlement.Id, previous,
            new { settlement.Decision, settlement.OriginalAmount, settlement.FinalAmount, settlement.Status, settlement.DueDate }, reason, actor);
        await db.SaveChangesAsync(ct);
        return CommercialResult.Ok(settlement);
    }

    /// <summary>Pago externo registrado por el superadministrador. El pago por pasarela queda para R6.</summary>
    public async Task<CommercialResult<Settlement>> RecordExternalPaymentAsync(Guid settlementId, string method, DateOnly paidOn, long expectedVersion,
        DateOnly today, CommercialActor actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(method) || method.Trim().Length is < 2 or > 100 || paidOn > today)
            return new(CommercialOutcome.Invalid, Error: "Se requiere medio de pago (2 a 100 caracteres) y una fecha no futura.");
        var settlement = await db.Settlements.SingleOrDefaultAsync(x => x.Id == settlementId, ct);
        if (settlement is null) return new(CommercialOutcome.NotFound);
        if (settlement.Version != expectedVersion) return new(CommercialOutcome.StaleVersion, CurrentVersion: settlement.Version);
        if (settlement.Status is not (SettlementStatuses.Pending or SettlementStatuses.Overdue))
            return new(CommercialOutcome.NotAllowed, Error: "Sólo puede pagarse una liquidación aprobada con saldo exigible.");
        var previous = new { settlement.Status };
        settlement.Status = SettlementStatuses.Paid; settlement.PaymentMethod = method.Trim(); settlement.PaidOn = paidOn;
        settlement.PaymentRecordedBy = actor.ActorId; settlement.PaymentRecordedAt = DateTimeOffset.UtcNow; settlement.Version++;
        foreach (var alert in await db.Alerts.Where(x => x.ContractId == settlement.ContractId && x.Kind == SettlementOverdueAlert && x.ResolvedAt == null).ToListAsync(ct))
            alert.ResolvedAt = DateTimeOffset.UtcNow;
        Audit(settlement.ClubId, settlement.DisciplineId, actor.ActorId, actor.ActorType, "settlement.paid-externally", "Settlement", settlement.Id, previous,
            new { settlement.Status, settlement.FinalAmount, settlement.PaymentMethod, settlement.PaidOn }, null, actor);
        await db.SaveChangesAsync(ct);
        return CommercialResult.Ok(settlement);
    }

    /// <summary>Marca como vencidas las liquidaciones impagas desde el día siguiente a su vencimiento y alerta, sin suspender.</summary>
    public async Task<int> ProcessOverdueAsync(DateOnly today, CancellationToken ct)
    {
        var overdue = await db.Settlements.Where(x => x.Status == SettlementStatuses.Pending && x.DueDate < today).ToListAsync(ct);
        foreach (var settlement in overdue)
        {
            settlement.Status = SettlementStatuses.Overdue; settlement.OverdueAlertedAt = DateTimeOffset.UtcNow; settlement.Version++;
            if (!await db.Alerts.AnyAsync(x => x.ContractId == settlement.ContractId && x.Kind == SettlementOverdueAlert && x.TargetDate == settlement.DueDate!.Value, ct))
                db.Alerts.Add(new CommercialAlert { Id = Guid.NewGuid(), ClubId = settlement.ClubId, DisciplineId = settlement.DisciplineId, ContractId = settlement.ContractId,
                    Kind = SettlementOverdueAlert, TargetDate = settlement.DueDate!.Value, ThresholdDays = 0, ResponsibleName = settlement.ResponsibleName, CreatedAt = DateTimeOffset.UtcNow });
            Audit(settlement.ClubId, settlement.DisciplineId, "worker", "System", "settlement.overdue", "Settlement", settlement.Id,
                new { Status = SettlementStatuses.Pending }, new { settlement.Status, settlement.DueDate }, null);
        }
        await db.SaveChangesAsync(ct);
        return overdue.Count;
    }

    public async Task<CommercialResult<CommercialSuspension>> SuspendAsync(Guid contractId, string reason, DateOnly today, CommercialActor actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length is < 3 or > 500)
            return new(CommercialOutcome.Invalid, Error: "La suspensión requiere un motivo de 3 a 500 caracteres.");
        var contract = await db.Contracts.SingleOrDefaultAsync(x => x.Id == contractId, ct);
        if (contract is null) return new(CommercialOutcome.NotFound);
        if (await db.Suspensions.AnyAsync(x => x.ContractId == contractId && x.ReactivatedOn == null, ct))
            return new(CommercialOutcome.Conflict, Error: "El responsable ya está suspendido.");
        var suspension = new CommercialSuspension { Id = Guid.NewGuid(), ClubId = contract.ClubId, DisciplineId = contract.DisciplineId, ContractId = contractId,
            SuspendedOn = today, Reason = reason.Trim(), SuspendedBy = actor.ActorId, CreatedAt = DateTimeOffset.UtcNow, Version = 1 };
        db.Suspensions.Add(suspension);
        Audit(contract.ClubId, contract.DisciplineId, actor.ActorId, actor.ActorType, "commercial.suspended", "CommercialSuspension", suspension.Id, null,
            new { suspension.SuspendedOn, suspension.ContractId }, suspension.Reason, actor);
        await db.SaveChangesAsync(ct);
        return CommercialResult.Ok(suspension);
    }

    public async Task<CommercialResult<CommercialSuspension>> ReactivateAsync(Guid contractId, bool enableRegularization, DateOnly today, CommercialActor actor, CancellationToken ct)
    {
        var suspension = await db.Suspensions.SingleOrDefaultAsync(x => x.ContractId == contractId && x.ReactivatedOn == null, ct);
        if (suspension is null) return new(CommercialOutcome.NotFound, Error: "El responsable no está suspendido.");
        suspension.ReactivatedOn = today; suspension.ReactivatedBy = actor.ActorId; suspension.RegularizationEnabled = enableRegularization; suspension.Version++;
        Audit(suspension.ClubId, suspension.DisciplineId, actor.ActorId, actor.ActorType, "commercial.reactivated", "CommercialSuspension", suspension.Id,
            new { suspension.SuspendedOn }, new { suspension.ReactivatedOn, suspension.RegularizationEnabled, Months = RegularizableMonths(suspension) }, null, actor);
        await db.SaveChangesAsync(ct);
        return CommercialResult.Ok(suspension);
    }

    /// <summary>Indica si el responsable de la disciplina está suspendido: bloquea altas, generación y modificaciones administrativas.</summary>
    public async Task<bool> IsSuspendedAsync(Guid disciplineId, CancellationToken ct)
    {
        var contract = await ResponsibleContractAsync(disciplineId, ct);
        return contract is not null && await db.Suspensions.AnyAsync(x => x.ContractId == contract.Id && x.ReactivatedOn == null, ct);
    }

    /// <summary>Meses completos sin generación por suspensión: desde el mes de suspensión hasta el anterior a la reactivación.</summary>
    public static IReadOnlyList<DateOnly> RegularizableMonths(CommercialSuspension suspension)
    {
        if (suspension.ReactivatedOn is not { } reactivated) return [];
        var months = new List<DateOnly>();
        for (var month = ContractService.Month(suspension.SuspendedOn); month < ContractService.Month(reactivated); month = month.AddMonths(1)) months.Add(month);
        return months;
    }

    /// <summary>Meses habilitados para regularizar la disciplina (sólo tras una suspensión comercial con regularización habilitada).</summary>
    public async Task<IReadOnlyList<DateOnly>> RegularizationMonthsAsync(Guid disciplineId, CancellationToken ct)
    {
        var contract = await ResponsibleContractAsync(disciplineId, ct);
        if (contract is null) return [];
        var suspensions = await db.Suspensions.Where(x => x.ContractId == contract.Id && x.RegularizationEnabled == true).ToListAsync(ct);
        return suspensions.SelectMany(RegularizableMonths).Distinct().Order().ToList();
    }

    private void Audit(Guid clubId, Guid? disciplineId, string actorId, string actorType, string action, string resourceType, Guid resourceId,
        object? previous, object values, string? reason, CommercialActor? actor = null) =>
        db.AuditEvents.Add(new CommercialAuditEvent { AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow, ClubId = clubId, DisciplineId = disciplineId,
            ActorId = actorId, ActorType = actorType, SessionId = actor?.SessionId, Action = action, ResourceType = resourceType, ResourceId = resourceId.ToString(),
            Result = "succeeded", PreviousValues = previous is null ? null : JsonSerializer.Serialize(previous),
            NewValues = JsonSerializer.Serialize(reason is null ? values : new { Values = values, Reason = reason }),
            CorrelationId = actor?.CorrelationId ?? Guid.NewGuid().ToString("N"), SchemaVersion = 1 });
}
