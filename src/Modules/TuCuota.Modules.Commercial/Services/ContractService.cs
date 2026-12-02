using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using TuCuota.Modules.Commercial.Domain;
using TuCuota.Modules.Commercial.Persistence;

namespace TuCuota.Modules.Commercial.Services;

public sealed record CommercialActor(string ActorId, string ActorType, string? SessionId, string CorrelationId);

public sealed record ContractConditions(int MinimumPayments, string PenaltyMode, decimal PenaltyAmount);

public enum CommercialOutcome { Succeeded, Invalid, NotFound, Conflict, StaleVersion, NotAllowed }

public sealed record CommercialResult<T>(CommercialOutcome Outcome, T? Value = default, string? Error = null, long? CurrentVersion = null);

public static class CommercialResult
{
    public static CommercialResult<T> Ok<T>(T value) => new(CommercialOutcome.Succeeded, value);
}

/// <summary>
/// Contratos comerciales, versiones, renovaciones, gracia y continuidad (SPEC-006 y SPEC-007).
/// Asume una transacción abierta con <c>app.club_id</c> del responsable. <c>today</c> es la fecha civil de Buenos Aires.
/// </summary>
public sealed class ContractService(CommercialDbContext db)
{
    public static DateOnly Month(DateOnly date) => new(date.Year, date.Month, 1);

    public async Task<CommercialResult<CommercialContract>> CreateAsync(Guid clubId, Guid? disciplineId, string responsibleName, DateOnly startMonth,
        DateOnly? endDate, ContractConditions conditions, DateOnly? graceEndMonth, CommercialActor actor, CancellationToken ct)
    {
        var error = ValidateName(responsibleName) ?? Validate(conditions) ?? ValidatePeriod(startMonth, endDate)
            ?? (graceEndMonth is { } g && Month(g) != g ? "La gracia se indica con el primer día de su último mes." : null);
        if (error is not null) return new CommercialResult<CommercialContract>(CommercialOutcome.Invalid, Error: error);
        if (await db.Contracts.AnyAsync(x => x.DisciplineId == disciplineId, ct))
            return new CommercialResult<CommercialContract>(CommercialOutcome.Conflict, Error: "El responsable ya tiene un contrato.");
        var now = DateTimeOffset.UtcNow;
        var contract = new CommercialContract { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, ResponsibleName = responsibleName.Trim(),
            GraceEndMonth = graceEndMonth, CreatedBy = actor.ActorId, CreatedAt = now, UpdatedAt = now, Version = 1 };
        var version = new ContractVersion { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, ContractId = contract.Id, Number = 1,
            Status = ContractVersionStatuses.Confirmed, StartMonth = startMonth, EndDate = endDate, MinimumPayments = conditions.MinimumPayments,
            PenaltyMode = conditions.PenaltyMode, PenaltyAmount = conditions.PenaltyAmount, ConfirmedBy = actor.ActorId, ConfirmedAt = now,
            CreatedBy = actor.ActorId, CreatedAt = now, UpdatedAt = now, Version = 1 };
        db.Contracts.Add(contract); db.Versions.Add(version);
        Record(contract, version.Id, "contract.created", null, new { contract.ResponsibleName, contract.DisciplineId, contract.GraceEndMonth,
            version.StartMonth, version.EndDate, version.MinimumPayments, version.PenaltyMode, version.PenaltyAmount }, null, actor);
        await db.SaveChangesAsync(ct);
        return CommercialResult.Ok(contract);
    }

    /// <summary>Versión vigente para un mes: la confirmada de inicio más reciente no posterior al mes.</summary>
    public Task<ContractVersion?> VersionForMonthAsync(Guid contractId, DateOnly month, CancellationToken ct) =>
        db.Versions.Where(x => x.ContractId == contractId && x.Status == ContractVersionStatuses.Confirmed && x.StartMonth <= Month(month))
            .OrderByDescending(x => x.StartMonth).FirstOrDefaultAsync(ct);

    /// <summary>Cambio de mínimo, importe o modalidad: rige el mes en curso completo y continúa (SPEC-006).</summary>
    public async Task<CommercialResult<ContractVersion>> ChangeConditionsAsync(Guid contractId, ContractConditions conditions, long expectedVersion,
        DateOnly today, CommercialActor actor, CancellationToken ct)
    {
        if (Validate(conditions) is { } error) return new CommercialResult<ContractVersion>(CommercialOutcome.Invalid, Error: error);
        var contract = await db.Contracts.SingleOrDefaultAsync(x => x.Id == contractId, ct);
        var version = contract is null ? null : await VersionForMonthAsync(contractId, today, ct);
        if (contract is null || version is null) return new CommercialResult<ContractVersion>(CommercialOutcome.NotFound);
        if (version.Version != expectedVersion) return new CommercialResult<ContractVersion>(CommercialOutcome.StaleVersion, CurrentVersion: version.Version);
        var previous = new { version.MinimumPayments, version.PenaltyMode, version.PenaltyAmount };
        version.MinimumPayments = conditions.MinimumPayments; version.PenaltyMode = conditions.PenaltyMode; version.PenaltyAmount = conditions.PenaltyAmount;
        version.Version++; version.UpdatedAt = DateTimeOffset.UtcNow;
        Record(contract!, version.Id, "contract.conditions-changed", previous,
            new { version.MinimumPayments, version.PenaltyMode, version.PenaltyAmount, AppliesFromMonth = Month(today) }, null, actor);
        await db.SaveChangesAsync(ct);
        return CommercialResult.Ok(version);
    }

    /// <summary>Extiende o acorta la gracia. Un mes actual cubierto que deja de estarlo conserva su exención (CON-021).</summary>
    public async Task<CommercialResult<CommercialContract>> ChangeGraceAsync(Guid contractId, DateOnly? graceEndMonth, long expectedVersion,
        DateOnly today, CommercialActor actor, CancellationToken ct)
    {
        if (graceEndMonth is { } g && Month(g) != g)
            return new CommercialResult<CommercialContract>(CommercialOutcome.Invalid, Error: "La gracia se indica con el primer día de su último mes.");
        var contract = await db.Contracts.SingleOrDefaultAsync(x => x.Id == contractId, ct);
        if (contract is null) return new CommercialResult<CommercialContract>(CommercialOutcome.NotFound);
        if (contract.Version != expectedVersion) return new CommercialResult<CommercialContract>(CommercialOutcome.StaleVersion, CurrentVersion: contract.Version);
        var month = Month(today); var previous = contract.GraceEndMonth;
        var wasCovered = previous is { } p && p >= month; var stillCovered = graceEndMonth is { } n && n >= month;
        if (wasCovered && !stillCovered && !await db.GraceExemptions.AnyAsync(x => x.ContractId == contractId && x.Month == month, ct))
            db.GraceExemptions.Add(new GraceExemptMonth { Id = Guid.NewGuid(), ClubId = contract.ClubId, DisciplineId = contract.DisciplineId,
                ContractId = contract.Id, Month = month, RecordedBy = actor.ActorId, RecordedAt = DateTimeOffset.UtcNow });
        contract.GraceEndMonth = graceEndMonth; contract.Version++; contract.UpdatedAt = DateTimeOffset.UtcNow;
        Record(contract, null, "contract.grace-changed", new { GraceEndMonth = previous },
            new { contract.GraceEndMonth, CurrentMonthKeptExempt = wasCovered && !stillCovered ? month : (DateOnly?)null }, null, actor);
        await db.SaveChangesAsync(ct);
        return CommercialResult.Ok(contract);
    }

    /// <summary>Un mes está exento por gracia si la gracia vigente lo cubre o si quedó protegido al acortarla.</summary>
    public async Task<bool> IsGraceExemptAsync(CommercialContract contract, DateOnly month, CancellationToken ct) =>
        contract.GraceEndMonth is { } end && end >= Month(month)
        || await db.GraceExemptions.AnyAsync(x => x.ContractId == contract.Id && x.Month == Month(month), ct);

    public async Task<CommercialResult<ContractVersion>> StartRenewalAsync(Guid contractId, DateOnly today, CommercialActor actor, CancellationToken ct)
    {
        var contract = await db.Contracts.SingleOrDefaultAsync(x => x.Id == contractId, ct);
        var current = contract is null ? null : await VersionForMonthAsync(contractId, today, ct);
        if (contract is null || current is null) return new CommercialResult<ContractVersion>(CommercialOutcome.NotFound);
        if (await PendingRenewalAsync(contractId, today, ct) is not null)
            return new CommercialResult<ContractVersion>(CommercialOutcome.Conflict, Error: "Ya existe una renovación en borrador o programada.");
        var number = await db.Versions.Where(x => x.ContractId == contractId).MaxAsync(x => x.Number, ct) + 1;
        var start = current.EndDate is { } end ? Month(end).AddMonths(1) : Month(today).AddMonths(1);
        if (start <= Month(today)) start = Month(today).AddMonths(1);
        var now = DateTimeOffset.UtcNow;
        var draft = new ContractVersion { Id = Guid.NewGuid(), ClubId = contract.ClubId, DisciplineId = contract.DisciplineId, ContractId = contractId,
            Number = number, Status = ContractVersionStatuses.Draft, StartMonth = start, EndDate = null, MinimumPayments = current.MinimumPayments,
            PenaltyMode = current.PenaltyMode, PenaltyAmount = current.PenaltyAmount, CopiedFromVersionId = current.Id,
            CreatedBy = actor.ActorId, CreatedAt = now, UpdatedAt = now, Version = 1 };
        db.Versions.Add(draft);
        Record(contract, draft.Id, "contract.renewal-drafted", null, Snapshot(draft), null, actor);
        await db.SaveChangesAsync(ct);
        return CommercialResult.Ok(draft);
    }

    /// <summary>Edita un borrador o una renovación confirmada que todavía no inició.</summary>
    public async Task<CommercialResult<ContractVersion>> EditRenewalAsync(Guid versionId, DateOnly startMonth, DateOnly? endDate, ContractConditions conditions,
        long expectedVersion, DateOnly today, CommercialActor actor, CancellationToken ct)
    {
        var error = Validate(conditions) ?? ValidatePeriod(startMonth, endDate);
        if (error is not null) return new CommercialResult<ContractVersion>(CommercialOutcome.Invalid, Error: error);
        var version = await db.Versions.SingleOrDefaultAsync(x => x.Id == versionId, ct);
        if (version is null) return new CommercialResult<ContractVersion>(CommercialOutcome.NotFound);
        if (version.Version != expectedVersion) return new CommercialResult<ContractVersion>(CommercialOutcome.StaleVersion, CurrentVersion: version.Version);
        if (!IsPendingRenewal(version, today))
            return new CommercialResult<ContractVersion>(CommercialOutcome.NotAllowed, Error: "Sólo se edita un borrador o una renovación que todavía no inició.");
        if (version.Status == ContractVersionStatuses.Confirmed && await OverlapAsync(version, startMonth, today, ct) is { } overlap)
            return new CommercialResult<ContractVersion>(CommercialOutcome.Conflict, Error: overlap);
        var previous = Snapshot(version);
        version.StartMonth = startMonth; version.EndDate = endDate; version.MinimumPayments = conditions.MinimumPayments;
        version.PenaltyMode = conditions.PenaltyMode; version.PenaltyAmount = conditions.PenaltyAmount; version.Version++; version.UpdatedAt = DateTimeOffset.UtcNow;
        var contract = await db.Contracts.SingleAsync(x => x.Id == version.ContractId, ct);
        Record(contract, version.Id, "contract.renewal-edited", previous, Snapshot(version), null, actor);
        await db.SaveChangesAsync(ct);
        return CommercialResult.Ok(version);
    }

    public async Task<CommercialResult<ContractVersion>> ConfirmRenewalAsync(Guid versionId, long expectedVersion, DateOnly today, CommercialActor actor, CancellationToken ct)
    {
        var version = await db.Versions.SingleOrDefaultAsync(x => x.Id == versionId, ct);
        if (version is null) return new CommercialResult<ContractVersion>(CommercialOutcome.NotFound);
        if (version.Version != expectedVersion) return new CommercialResult<ContractVersion>(CommercialOutcome.StaleVersion, CurrentVersion: version.Version);
        if (version.Status != ContractVersionStatuses.Draft) return new CommercialResult<ContractVersion>(CommercialOutcome.NotAllowed, Error: "Sólo se confirma un borrador.");
        if (await OverlapAsync(version, version.StartMonth, today, ct) is { } overlap)
            return new CommercialResult<ContractVersion>(CommercialOutcome.Conflict, Error: overlap);
        version.Status = ContractVersionStatuses.Confirmed; version.ConfirmedBy = actor.ActorId; version.ConfirmedAt = DateTimeOffset.UtcNow;
        version.Version++; version.UpdatedAt = DateTimeOffset.UtcNow;
        var contract = await db.Contracts.SingleAsync(x => x.Id == version.ContractId, ct);
        Record(contract, version.Id, "contract.renewal-confirmed", null, Snapshot(version), null, actor);
        await db.SaveChangesAsync(ct);
        return CommercialResult.Ok(version);
    }

    public async Task<CommercialResult<ContractVersion>> CancelRenewalAsync(Guid versionId, string reason, long expectedVersion, DateOnly today,
        CommercialActor actor, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length is < 3 or > 500)
            return new CommercialResult<ContractVersion>(CommercialOutcome.Invalid, Error: "La cancelación requiere una justificación de 3 a 500 caracteres.");
        var version = await db.Versions.SingleOrDefaultAsync(x => x.Id == versionId, ct);
        if (version is null) return new CommercialResult<ContractVersion>(CommercialOutcome.NotFound);
        if (version.Version != expectedVersion) return new CommercialResult<ContractVersion>(CommercialOutcome.StaleVersion, CurrentVersion: version.Version);
        if (!IsPendingRenewal(version, today) || version.Number == 1)
            return new CommercialResult<ContractVersion>(CommercialOutcome.NotAllowed, Error: "Sólo puede cancelarse una renovación que todavía no inició.");
        var previous = Snapshot(version);
        version.Status = ContractVersionStatuses.Cancelled; version.CancellationReason = reason.Trim(); version.CancelledBy = actor.ActorId;
        version.CancelledAt = DateTimeOffset.UtcNow; version.Version++; version.UpdatedAt = DateTimeOffset.UtcNow;
        var contract = await db.Contracts.SingleAsync(x => x.Id == version.ContractId, ct);
        Record(contract, version.Id, "contract.renewal-cancelled", previous, Snapshot(version), version.CancellationReason, actor);
        await db.SaveChangesAsync(ct);
        return CommercialResult.Ok(version);
    }

    /// <summary>Autoriza o extiende la continuidad temporal de un contrato vencido hasta una fecha límite.</summary>
    public async Task<CommercialResult<CommercialContract>> AuthorizeContinuityAsync(Guid contractId, DateOnly until, long expectedVersion, DateOnly today,
        CommercialActor actor, CancellationToken ct)
    {
        var contract = await db.Contracts.SingleOrDefaultAsync(x => x.Id == contractId, ct);
        if (contract is null) return new CommercialResult<CommercialContract>(CommercialOutcome.NotFound);
        if (contract.Version != expectedVersion) return new CommercialResult<CommercialContract>(CommercialOutcome.StaleVersion, CurrentVersion: contract.Version);
        var expiry = await ExpiryDateAsync(contract, today, ct);
        if (expiry is null || expiry >= today)
            return new CommercialResult<CommercialContract>(CommercialOutcome.NotAllowed, Error: "La continuidad sólo se autoriza para un contrato vencido.");
        if (until <= today) return new CommercialResult<CommercialContract>(CommercialOutcome.Invalid, Error: "La fecha límite debe ser posterior a hoy.");
        var previous = contract.ContinuityUntil;
        contract.ContinuityUntil = until; contract.Version++; contract.UpdatedAt = DateTimeOffset.UtcNow;
        Record(contract, null, previous is null ? "contract.continuity-authorized" : "contract.continuity-extended",
            new { ContinuityUntil = previous }, new { contract.ContinuityUntil, ExpiredOn = expiry }, null, actor);
        await db.SaveChangesAsync(ct);
        return CommercialResult.Ok(contract);
    }

    /// <summary>Fecha final efectiva: la de la versión vigente, salvo que exista una renovación confirmada posterior.</summary>
    public async Task<DateOnly?> ExpiryDateAsync(CommercialContract contract, DateOnly today, CancellationToken ct)
    {
        var current = await VersionForMonthAsync(contract.Id, today, ct);
        if (current?.EndDate is not { } end) return null;
        var renewed = await db.Versions.AnyAsync(x => x.ContractId == contract.Id && x.Status == ContractVersionStatuses.Confirmed && x.StartMonth > current.StartMonth, ct);
        return renewed ? null : end;
    }

    private async Task<ContractVersion?> PendingRenewalAsync(Guid contractId, DateOnly today, CancellationToken ct)
    {
        var month = Month(today);
        return await db.Versions.FirstOrDefaultAsync(x => x.ContractId == contractId && (x.Status == ContractVersionStatuses.Draft
            || (x.Status == ContractVersionStatuses.Confirmed && x.StartMonth > month)), ct);
    }

    private static bool IsPendingRenewal(ContractVersion version, DateOnly today) =>
        version.Status == ContractVersionStatuses.Draft || (version.Status == ContractVersionStatuses.Confirmed && version.StartMonth > Month(today));

    private async Task<string?> OverlapAsync(ContractVersion version, DateOnly startMonth, DateOnly today, CancellationToken ct)
    {
        if (startMonth <= Month(today)) return "La renovación debe comenzar en un mes futuro.";
        var current = await VersionForMonthAsync(version.ContractId, today, ct);
        if (current is not null && current.Id != version.Id && current.EndDate is { } end && end >= startMonth)
            return "La renovación se superpone con la vigencia del contrato actual.";
        var other = await db.Versions.AnyAsync(x => x.ContractId == version.ContractId && x.Id != version.Id
            && x.Status == ContractVersionStatuses.Confirmed && x.StartMonth > Month(today), ct);
        return other ? "Ya existe otra renovación programada." : null;
    }

    private static string? Validate(ContractConditions x) =>
        x.MinimumPayments is < 0 or > 1_000_000 ? "El mínimo mensual debe estar entre 0 y 1.000.000 pagos."
        : x.PenaltyMode is not (PenaltyModes.FixedMonthly or PenaltyModes.PerMissingPayment) ? "La modalidad debe ser FixedMonthly o PerMissingPayment."
        : x.PenaltyAmount < 0 || decimal.Round(x.PenaltyAmount, 2, MidpointRounding.AwayFromZero) != x.PenaltyAmount ? "El importe debe ser no negativo y tener como máximo dos decimales."
        : null;

    private static string? ValidatePeriod(DateOnly startMonth, DateOnly? endDate) =>
        Month(startMonth) != startMonth ? "El inicio se indica con el primer día del mes."
        : endDate is { } end && end < startMonth ? "La finalización no puede ser anterior al inicio." : null;

    private static string? ValidateName(string name) =>
        string.IsNullOrWhiteSpace(name) || name.Trim().Length is < 2 or > 200 ? "El responsable debe tener entre 2 y 200 caracteres." : null;

    private static object Snapshot(ContractVersion x) => new { x.Number, x.Status, x.StartMonth, x.EndDate, x.MinimumPayments, x.PenaltyMode, x.PenaltyAmount, x.CancellationReason };

    private void Record(CommercialContract contract, Guid? versionId, string kind, object? previous, object values, string? reason, CommercialActor actor)
    {
        var now = DateTimeOffset.UtcNow;
        var previousJson = previous is null ? null : JsonSerializer.Serialize(previous); var valuesJson = JsonSerializer.Serialize(values);
        db.Changes.Add(new ContractChange { Id = Guid.NewGuid(), ClubId = contract.ClubId, DisciplineId = contract.DisciplineId, ContractId = contract.Id,
            ContractVersionId = versionId, Kind = kind, PreviousValues = previousJson, NewValues = valuesJson, Reason = reason, ChangedBy = actor.ActorId, ChangedAt = now });
        db.AuditEvents.Add(new CommercialAuditEvent { AuditId = Guid.NewGuid(), OccurredAt = now, ClubId = contract.ClubId, DisciplineId = contract.DisciplineId,
            ActorId = actor.ActorId, ActorType = actor.ActorType, SessionId = actor.SessionId, Action = kind, ResourceType = versionId is null ? "CommercialContract" : "ContractVersion",
            ResourceId = (versionId ?? contract.Id).ToString(), Result = "succeeded", PreviousValues = previousJson, NewValues = valuesJson,
            CorrelationId = actor.CorrelationId, SchemaVersion = 1 });
    }
}
