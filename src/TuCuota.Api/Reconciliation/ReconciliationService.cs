using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TuCuota.Api.Payments;
using TuCuota.Modules.Notifications.Domain;
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Payments.Gateway;
using TuCuota.Modules.Payments.Persistence;
using TuCuota.Modules.Reconciliation.Domain;
using TuCuota.Modules.Reconciliation.Persistence;

namespace TuCuota.Api.Reconciliation;

public sealed record ReconciliationActor(string Id, string Role, string CorrelationId)
{
    public bool IsSuperadministrator => string.Equals(Role, "Superadministrator", StringComparison.Ordinal);
    public static ReconciliationActor System(string provider) => new($"system:{provider}", "System", "reconciliation-scheduler");
}

public sealed record RunRequest(string Mode, DateOnly? From, DateOnly? To, string? Operation);

public enum RunFailure { None, InvalidMode, InvalidRange, OperationRequired, OperationOutOfScope, InProgress }

public sealed record RunOutcome(RunFailure Failure, IReadOnlyList<ReconciliationRun> Runs);

public enum DifferenceFailure { None, NotFound, InvalidTransition, TypeRequired, TypeInactive, ReasonRequired, AlreadyReopened, OpenDifferenceExists }

public sealed record DifferenceOutcome(DifferenceFailure Failure, ReconciliationDifference? Difference);

/// <summary>
/// R6.7 — Conciliación esencial (SPEC-009, SPEC-010; E11, E12). Compara cada cobro online aprobado con la liquidación que informa la pasarela y
/// registra diferencias sin modificar nunca el pago original. Las ejecuciones sobre una misma disciplina no corren a la vez (bloqueo asesor de
/// PostgreSQL) y una misma situación nunca crea dos diferencias.
/// </summary>
public sealed partial class ReconciliationService(ReconciliationDbContext db, PaymentsDbContext payments, IPaymentGateway gateway,
    GatewayConnectionService connections, IncidentService incidents, TimeProvider clock, ILogger<ReconciliationService> logger)
{
    public const int MaxRangeDays = 92;
    private const int MaxOperationsPerRun = 500;
    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    // ---------------------------------------------------------------- Configuración global (SPEC-010)

    public async Task<ReconciliationSetting> SettingAsync(CancellationToken ct) =>
        await db.Settings.AsNoTracking().OrderByDescending(x => x.ChangedAt).FirstOrDefaultAsync(ct) ?? ReconciliationSetting.Default();

    public Task<List<ReconciliationSetting>> SettingHistoryAsync(CancellationToken ct) =>
        db.Settings.AsNoTracking().OrderByDescending(x => x.ChangedAt).Take(50).ToListAsync(ct);

    public async Task<ReconciliationSetting> SetSettingAsync(int intervalHours, int alertDays, string? reason, ReconciliationActor actor, CancellationToken ct)
    {
        var setting = new ReconciliationSetting
        {
            Id = Guid.NewGuid(), IntervalHours = intervalHours, AlertDays = alertDays, ChangedBy = actor.Id, ChangedAt = clock.GetUtcNow(),
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
        };
        db.Settings.Add(setting);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return setting;
    }

    // ---------------------------------------------------------------- Catálogo de resoluciones (SPEC-009)

    public Task<List<ResolutionType>> ResolutionTypesAsync(bool includeInactive, CancellationToken ct) =>
        db.ResolutionTypes.AsNoTracking().Where(x => includeInactive || x.IsActive).OrderBy(x => x.Name).ToListAsync(ct);

    public Task<List<ResolutionTypeChange>> ResolutionTypeChangesAsync(CancellationToken ct) =>
        db.ResolutionTypeChanges.AsNoTracking().OrderByDescending(x => x.ChangedAt).Take(200).ToListAsync(ct);

    public async Task<ResolutionType?> SaveResolutionTypeAsync(Guid? id, string name, string description, bool isActive, ReconciliationActor actor,
        CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        ResolutionType type;
        string? before = null;
        if (id is null)
        {
            type = new ResolutionType { Id = Guid.NewGuid(), Name = name, Description = description, IsActive = isActive, CreatedAt = now, UpdatedAt = now };
            db.ResolutionTypes.Add(type);
        }
        else
        {
            var found = await db.ResolutionTypes.SingleOrDefaultAsync(x => x.Id == id, ct);
            if (found is null) return null;
            type = found;
            before = JsonSerializer.Serialize(new { type.Name, type.Description, type.IsActive }, Json);
            type.Name = name; type.Description = description; type.IsActive = isActive; type.UpdatedAt = now; type.Version++;
        }
        db.ResolutionTypeChanges.Add(new ResolutionTypeChange
        {
            Id = Guid.NewGuid(), ResolutionTypeId = type.Id, ChangedBy = actor.Id, ChangedAt = now, Before = before,
            After = JsonSerializer.Serialize(new { type.Name, type.Description, type.IsActive }, Json),
        });
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return type;
    }

    // ---------------------------------------------------------------- Consultas

    public async Task<List<ReconciliationDifference>> DifferencesAsync(Guid clubId, Guid? disciplineId, CancellationToken ct) =>
        await InScopeAsync(clubId, disciplineId, () => db.Differences.AsNoTracking().IgnoreQueryFilters()
            .Where(x => x.ClubId == clubId && (disciplineId == null || x.DisciplineId == disciplineId))
            .OrderBy(x => x.Status == DifferenceStatuses.Resolved).ThenByDescending(x => x.DetectedAt).Take(500).ToListAsync(ct), ct);

    public async Task<List<ReconciliationRun>> RunsAsync(Guid clubId, Guid? disciplineId, CancellationToken ct) =>
        await InScopeAsync(clubId, disciplineId, () => db.Runs.AsNoTracking().IgnoreQueryFilters()
            .Where(x => x.ClubId == clubId && (disciplineId == null || x.DisciplineId == disciplineId))
            .OrderByDescending(x => x.StartedAt).Take(100).ToListAsync(ct), ct);

    public async Task<List<ReconciliationRunItem>> RunItemsAsync(Guid clubId, Guid? disciplineId, Guid runId, CancellationToken ct) =>
        await InScopeAsync(clubId, disciplineId, () => db.RunItems.AsNoTracking().IgnoreQueryFilters()
            .Where(x => x.ClubId == clubId && x.RunId == runId && (disciplineId == null || x.DisciplineId == disciplineId))
            .OrderBy(x => x.CheckedAt).ToListAsync(ct), ct);

    public async Task<List<Settlement>> SettlementsAsync(Guid clubId, Guid? disciplineId, CancellationToken ct) =>
        await InScopeAsync(clubId, disciplineId, () => db.Settlements.AsNoTracking().IgnoreQueryFilters()
            .Where(x => x.ClubId == clubId && (disciplineId == null || x.DisciplineId == disciplineId))
            .OrderByDescending(x => x.ApprovedAt).Take(500).ToListAsync(ct), ct);

    // ---------------------------------------------------------------- Ejecuciones (SPEC-010)

    /// <summary>
    /// Ejecución manual. El ámbito ya viene autorizado por el endpoint: el administrador sólo su disciplina; el superadministrador cualquier club o
    /// disciplina. Una operación ajena al ámbito se rechaza (AC-010-11).
    /// </summary>
    public async Task<RunOutcome> RunManualAsync(Guid clubId, Guid? disciplineId, RunRequest request, ReconciliationActor actor, CancellationToken ct)
    {
        if (request.Mode is not (RunModes.AllPending or RunModes.DateRange or RunModes.Operation)) return new(RunFailure.InvalidMode, []);
        if (request.Mode == RunModes.DateRange && (request.From is not { } from || request.To is not { } to || to < from || to.DayNumber - from.DayNumber > MaxRangeDays))
            return new(RunFailure.InvalidRange, []);
        if (request.Mode == RunModes.Operation && string.IsNullOrWhiteSpace(request.Operation)) return new(RunFailure.OperationRequired, []);

        List<Guid> disciplines;
        if (request.Mode == RunModes.Operation)
        {
            var checkout = await FindOperationAsync(clubId, disciplineId, request.Operation!.Trim(), ct);
            if (checkout is null) return new(RunFailure.OperationOutOfScope, []);
            disciplines = [checkout.Value.DisciplineId];
        }
        else disciplines = disciplineId is { } d ? [d] : await DisciplinesWithOnlinePaymentsAsync(clubId, ct);

        var runs = new List<ReconciliationRun>();
        foreach (var discipline in disciplines)
        {
            var run = await RunDisciplineAsync(clubId, discipline, RunTriggers.Manual, null, request, actor, ct);
            if (run is null) return new(RunFailure.InProgress, runs);
            runs.Add(run);
        }
        return new(RunFailure.None, runs);
    }

    /// <summary>
    /// E12: conciliación automática a las 06:00 de Buenos Aires (y cada intervalo configurado). Reserva el horario una sola vez aunque haya
    /// varias instancias; devuelve el horario reservado o <c>null</c> si ya se ejecutó.
    /// </summary>
    public async Task<DateTimeOffset?> ClaimScheduleAsync(CancellationToken ct)
    {
        var setting = await SettingAsync(ct);
        var slot = ReconciliationCalendar.LastSlot(clock.GetUtcNow(), setting.IntervalHours);
        if (await db.Schedules.AsNoTracking().AnyAsync(x => x.ScheduledFor == slot, ct)) return null;
        db.Schedules.Add(new ReconciliationSchedule { ScheduledFor = slot, StartedAt = clock.GetUtcNow() });
        try { await db.SaveChangesAsync(ct); return slot; }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return null;
        }
        finally { db.ChangeTracker.Clear(); }
    }

    /// <summary>Concilia las disciplinas de un club para el horario reservado. Requiere el club en el contexto de la unidad de trabajo.</summary>
    public async Task<(int Disciplines, int Failures)> RunScheduledClubAsync(Guid clubId, DateTimeOffset slot, CancellationToken ct)
    {
        int disciplines = 0, failures = 0;
        var actor = ReconciliationActor.System(gateway.Provider);
        var request = new RunRequest(RunModes.AllPending, null, null, null);
        foreach (var disciplineId in await DisciplinesWithOnlinePaymentsAsync(clubId, ct))
        {
            var run = await RunDisciplineAsync(clubId, disciplineId, RunTriggers.Automatic, slot, request, actor, ct);
            disciplines++;
            if (run?.Result is RunResults.Failed or RunResults.PartiallyFailed) failures++;
        }
        return (disciplines, failures);
    }

    public async Task FinishScheduleAsync(DateTimeOffset slot, int disciplines, int failures, CancellationToken ct)
    {
        await db.Schedules.Where(x => x.ScheduledFor == slot).ExecuteUpdateAsync(x => x
            .SetProperty(s => s.FinishedAt, clock.GetUtcNow()).SetProperty(s => s.Disciplines, disciplines).SetProperty(s => s.Failures, failures), ct);
    }

    /// <summary>
    /// Procesa una disciplina con el bloqueo asesor tomado. Devuelve <c>null</c> si otra ejecución manual incompatible está en curso; una automática
    /// queda registrada como omitida.
    /// </summary>
    private async Task<ReconciliationRun?> RunDisciplineAsync(Guid clubId, Guid disciplineId, string trigger, DateTimeOffset? scheduledFor, RunRequest request,
        ReconciliationActor actor, CancellationToken ct)
    {
        await using var lockConnection = new NpgsqlConnection(db.Database.GetConnectionString());
        await lockConnection.OpenAsync(ct);
        var locked = await TryLockAsync(lockConnection, disciplineId, ct);
        if (!locked && trigger == RunTriggers.Manual) return null;

        var run = new ReconciliationRun
        {
            Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, Provider = gateway.Provider, Trigger = trigger, ScheduledFor = scheduledFor,
            Mode = request.Mode, From = request.From, To = request.To, Operation = request.Operation?.Trim(), RequestedBy = actor.Id, RequestedRole = actor.Role,
            CorrelationId = actor.CorrelationId, StartedAt = clock.GetUtcNow(), Result = locked ? RunResults.Running : RunResults.Skipped,
        };
        if (!locked) run.FinishedAt = run.StartedAt;
        try
        {
            await InScopeAsync(clubId, disciplineId, async () =>
            {
                db.Runs.Add(run);
                if (trigger == RunTriggers.Manual)
                    db.AuditEvents.Add(Audit(clubId, disciplineId, actor, "reconciliation.run.started", "ReconciliationRun", run.Id.ToString(), null,
                        new { run.Mode, run.From, run.To, run.Operation }));
                await db.SaveChangesAsync(ct);
                return true;
            }, ct);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return null;
        }
        db.ChangeTracker.Clear();
        if (!locked) return run;

        try
        {
            await ProcessAsync(run, request, ct);
        }
        finally
        {
            await UnlockAsync(lockConnection, disciplineId, CancellationToken.None);
        }
        return run;
    }

    private async Task ProcessAsync(ReconciliationRun run, RunRequest request, CancellationToken ct)
    {
        var clubId = run.ClubId; var disciplineId = run.DisciplineId;
        var errors = new List<string>();
        try
        {
            var candidates = await CandidatesAsync(clubId, disciplineId, request, ct);
            if (request.Mode != RunModes.Operation) run.DifferencesCreated += await ImportLateApprovalsAsync(run, ct);
            var tokens = new Dictionary<Guid, string?>();
            foreach (var checkout in candidates)
            {
                run.Processed++;
                GatewaySettlement settlement;
                try
                {
                    if (checkout.ConnectionId is not { } connectionId) throw new GatewayUnavailableException("checkout_without_connection");
                    if (!tokens.TryGetValue(connectionId, out var token)) tokens[connectionId] = token = await connections.GetTokenAsync(clubId, disciplineId, connectionId, ct);
                    if (token is null) throw new GatewayUnavailableException("connection_not_found");
                    settlement = await gateway.GetSettlementAsync(CheckoutReference.Format(clubId, checkout.Id), token, ct);
                }
                catch (Exception exception) when (exception is GatewayUnavailableException or GatewayAuthorizationException or HttpRequestException
                    or TaskCanceledException && !ct.IsCancellationRequested)
                {
                    // AC-010-07: el error se registra y la liquidación queda como estaba, para reconsultarse después.
                    var error = exception is GatewayUnavailableException or GatewayAuthorizationException ? exception.Message : exception.GetType().Name;
                    run.Errors++; errors.Add(error);
                    await RecordItemAsync(run, checkout.Id, "Error", error, ct);
                    continue;
                }
                var (created, updated) = await ApplyAsync(run, checkout, settlement, ct);
                run.DifferencesCreated += created; run.DifferencesUpdated += updated;
                switch (settlement.State)
                {
                    case GatewaySettlementState.Released: run.Settled++; break;
                    case GatewaySettlementState.Pending: run.Pending++; break;
                    case GatewaySettlementState.NotFound: run.Missing++; break;
                    case GatewaySettlementState.Reversed: run.Reversed++; break;
                }
            }
            run.Result = run.Errors == 0 ? RunResults.Succeeded : run.Errors == run.Processed ? RunResults.Failed : RunResults.PartiallyFailed;
        }
#pragma warning disable CA1031 // Una falla inesperada queda registrada en la ejecución; nunca deja estados financieros a medias.
        catch (Exception exception) when (!ct.IsCancellationRequested)
#pragma warning restore CA1031
        {
            LogRunFailed(logger, run.Id, exception);
            run.Result = RunResults.Failed; errors.Add(exception.GetType().Name);
        }
        run.FinishedAt = clock.GetUtcNow();
        run.ErrorSummary = errors.Count == 0 ? null : Cut(string.Join(", ", errors.Distinct(StringComparer.Ordinal)), 500);
        await InScopeAsync(run.ClubId, run.DisciplineId, async () =>
        {
            db.Runs.Update(run);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        db.ChangeTracker.Clear();

        // E13: la falla de consulta se agrupa por disciplina y proveedor; la primera ejecución que vuelve a consultar con éxito la resuelve.
        if (run.Result == RunResults.Failed && run.Processed > 0)
            await incidents.RaiseAsync(run.ClubId, run.DisciplineId, run.Provider, IncidentTypes.ReconciliationFailed, "Conciliación sin respuesta de la pasarela",
                $"La conciliación no pudo consultar {run.Errors} operaciones ({run.ErrorSummary}). Se vuelven a consultar en la próxima ejecución; no se modificó ningún estado.", ct);
        else if (run.Processed > run.Errors)
            await incidents.ResolveAsync(run.ClubId, run.DisciplineId, run.Provider, IncidentTypes.ReconciliationFailed, IncidentResolutionSources.Automatic, null,
                $"run:{run.Id}", ct);
    }

    /// <summary>Actualiza la liquidación (nunca el pago) y crea, actualiza o despeja las diferencias de la operación.</summary>
    private async Task<(int Created, int Updated)> ApplyAsync(ReconciliationRun run, CandidateCheckout checkout, GatewaySettlement result, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        int created = 0, updated = 0;
        await InScopeAsync(run.ClubId, run.DisciplineId, async () =>
        {
            var settlement = await db.Settlements.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.CheckoutId == checkout.Id, ct);
            if (settlement is null)
            {
                settlement = new Settlement
                {
                    Id = Guid.NewGuid(), ClubId = run.ClubId, DisciplineId = run.DisciplineId, CheckoutId = checkout.Id, PaymentId = checkout.PaymentId,
                    Provider = checkout.Provider, ExternalReference = CheckoutReference.Format(run.ClubId, checkout.Id), Recipient = checkout.Recipient,
                    ApprovedAt = checkout.ApprovedAt, PaidOn = ReconciliationCalendar.LocalDate(checkout.ApprovedAt), ExpectedGross = checkout.Total,
                    ExpectedPlatformFee = checkout.ServiceCharge, FeesAmount = checkout.FeesTotal, Currency = checkout.Currency, Status = SettlementStatuses.Pending,
                    CreatedAt = now,
                };
                db.Settlements.Add(settlement);
            }
            else settlement.Version++;
            settlement.Status = result.State switch
            {
                GatewaySettlementState.Released => SettlementStatuses.Settled,
                GatewaySettlementState.Reversed => SettlementStatuses.Reversed,
                GatewaySettlementState.NotFound => SettlementStatuses.Missing,
                _ => SettlementStatuses.Pending,
            };
            settlement.ProviderPaymentId = result.ProviderPaymentId ?? settlement.ProviderPaymentId ?? checkout.ProviderPaymentId;
            settlement.SettledGross = result.GrossAmount; settlement.GatewayFee = result.GatewayFee; settlement.PlatformFee = result.PlatformFee;
            settlement.NetAmount = result.NetAmount; settlement.ExpectedReleaseAt = result.ReleaseDate;
            settlement.SettledAt = result.State == GatewaySettlementState.Released ? settlement.SettledAt ?? result.ReleaseDate ?? now : null;
            settlement.LastCheckedAt = now; settlement.LastRunId = run.Id; settlement.LastError = null;

            var observed = Observe(checkout, result, now);
            var open = await db.Differences.IgnoreQueryFilters()
                .Where(x => x.CheckoutId == checkout.Id && x.Status != DifferenceStatuses.Resolved && x.Kind != DifferenceKinds.ApprovedAfterRelease).ToListAsync(ct);
            foreach (var difference in open.Where(d => observed.All(o => o.Kind != d.Kind) && d.ClearedAt is null))
            {
                difference.ClearedAt = now; difference.Version++; updated++;
            }
            foreach (var o in observed)
            {
                var current = open.SingleOrDefault(d => d.Kind == o.Kind);
                if (current is not null)
                {
                    current.Fingerprint = o.Fingerprint; current.ExpectedAmount = o.Expected; current.SettledAmount = o.Settled;
                    current.DifferenceAmount = o.Amount; current.Detail = o.Detail; current.LastSeenAt = now; current.ClearedAt = null;
                    current.OperationReference = settlement.ProviderPaymentId ?? settlement.ExternalReference; current.Version++;
                    updated++;
                    continue;
                }
                // La misma situación ya resuelta no vuelve a abrirse sola: sólo el superadministrador reabre (E11).
                if (await db.Differences.IgnoreQueryFilters().AnyAsync(x => x.CheckoutId == checkout.Id && x.Kind == o.Kind && x.Fingerprint == o.Fingerprint, ct))
                    continue;
                db.Differences.Add(new ReconciliationDifference
                {
                    Id = Guid.NewGuid(), ClubId = run.ClubId, DisciplineId = run.DisciplineId, Provider = checkout.Provider, Kind = o.Kind,
                    CheckoutId = checkout.Id, PaymentId = checkout.PaymentId, SettlementId = settlement.Id,
                    OperationReference = settlement.ProviderPaymentId ?? settlement.ExternalReference, Recipient = checkout.Recipient,
                    ExpectedAmount = o.Expected, SettledAmount = o.Settled, DifferenceAmount = o.Amount, Fingerprint = o.Fingerprint, Detail = o.Detail,
                    Status = DifferenceStatuses.Detected, DetectedAt = now, DetectedByRunId = run.Id, LastSeenAt = now,
                });
                created++;
            }
            db.RunItems.Add(Item(run, checkout.Id, settlement.Status, result.Detail, now));
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        db.ChangeTracker.Clear();
        return (created, updated);
    }

    private sealed record Observation(string Kind, string Fingerprint, decimal Expected, decimal? Settled, decimal Amount, string? Detail);

    /// <summary>Situaciones que la liquidación muestra respecto de lo esperado (AC-009-03).</summary>
    private static List<Observation> Observe(CandidateCheckout checkout, GatewaySettlement result, DateTimeOffset now)
    {
        var list = new List<Observation>();
        switch (result.State)
        {
            case GatewaySettlementState.NotFound:
                list.Add(new(DifferenceKinds.MissingOperation, "missing", checkout.Total, null, -checkout.Total, result.Detail));
                break;
            case GatewaySettlementState.Reversed:
                list.Add(new(DifferenceKinds.Reversed, $"reversed:{result.Detail}", checkout.Total, 0m, -checkout.Total, result.Detail));
                break;
            default:
                if (result.GrossAmount is { } gross && gross != checkout.Total)
                    list.Add(new(DifferenceKinds.AmountMismatch, $"gross:{gross:0.00}", checkout.Total, gross, gross - checkout.Total, "gross_amount"));
                else if (result.PlatformFee is { } platform && platform != checkout.ServiceCharge)
                    list.Add(new(DifferenceKinds.AmountMismatch, $"platform:{platform:0.00}", checkout.ServiceCharge, platform, platform - checkout.ServiceCharge,
                        "platform_fee"));
                if (result.State == GatewaySettlementState.Pending && result.ReleaseDate is { } release && release < now)
                    list.Add(new(DifferenceKinds.PendingSettlement, $"pending:{release:yyyy-MM-dd}", result.NetAmount ?? checkout.Total, 0m,
                        -(result.NetAmount ?? checkout.Total), $"release_overdue:{release:yyyy-MM-dd}"));
                break;
        }
        return list;
    }

    /// <summary>R6.6: los cobros informados después de liberar un pago incierto pasan a la revisión de conciliación (E11).</summary>
    private async Task<int> ImportLateApprovalsAsync(ReconciliationRun run, CancellationToken ct)
    {
        List<PaymentDiscrepancy> late;
        await using (var read = await payments.Database.BeginTransactionAsync(ct))
        {
            await OnlineCheckoutService.ScopeAsync(payments, run.ClubId, run.DisciplineId, ct);
            late = await payments.Discrepancies.AsNoTracking().IgnoreQueryFilters()
                .Where(x => x.ClubId == run.ClubId && x.DisciplineId == run.DisciplineId && x.Kind == DiscrepancyKinds.ApprovedAfterRelease).ToListAsync(ct);
            await read.CommitAsync(ct);
        }
        if (late.Count == 0) return 0;
        var now = clock.GetUtcNow();
        var created = 0;
        await InScopeAsync(run.ClubId, run.DisciplineId, async () =>
        {
            foreach (var d in late)
            {
                var fingerprint = $"late:{d.ProviderPaymentId ?? d.Id.ToString()}";
                if (await db.Differences.IgnoreQueryFilters().AnyAsync(x => x.CheckoutId == d.CheckoutId && x.Kind == DifferenceKinds.ApprovedAfterRelease
                        && x.Fingerprint == fingerprint, ct))
                    continue;
                db.Differences.Add(new ReconciliationDifference
                {
                    Id = Guid.NewGuid(), ClubId = run.ClubId, DisciplineId = run.DisciplineId, Provider = gateway.Provider, Kind = DifferenceKinds.ApprovedAfterRelease,
                    CheckoutId = d.CheckoutId, OperationReference = d.ProviderPaymentId ?? d.CheckoutId.ToString(), ExpectedAmount = 0m,
                    SettledAmount = d.Amount, DifferenceAmount = d.Amount ?? 0m, Fingerprint = fingerprint, Detail = "approved_after_release",
                    Status = DifferenceStatuses.Detected, DetectedAt = d.DetectedAt, DetectedByRunId = run.Id, LastSeenAt = now,
                });
                created++;
            }
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        db.ChangeTracker.Clear();
        return created;
    }

    private sealed record CandidateCheckout(Guid Id, Guid DisciplineId, Guid PaymentId, string Provider, Guid? ConnectionId, string? Recipient,
        DateTimeOffset ApprovedAt, decimal Total, decimal ServiceCharge, decimal FeesTotal, string Currency, string? ProviderPaymentId);

    private async Task<List<CandidateCheckout>> CandidatesAsync(Guid clubId, Guid disciplineId, RunRequest request, CancellationToken ct)
    {
        HashSet<Guid> finished;
        if (request.Mode == RunModes.AllPending)
        {
            // "Pendientes": sin liquidación consultada o todavía pendiente o faltante (SPEC-010: una ejecución posterior reconsulta).
            finished = (await InScopeAsync(clubId, disciplineId, () => db.Settlements.AsNoTracking().IgnoreQueryFilters()
                .Where(x => x.ClubId == clubId && x.DisciplineId == disciplineId
                    && (x.Status == SettlementStatuses.Settled || x.Status == SettlementStatuses.Reversed))
                .Select(x => x.CheckoutId).ToListAsync(ct), ct)).ToHashSet();
        }
        else finished = [];

        await using var read = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
        var query = payments.Checkouts.AsNoTracking().IgnoreQueryFilters()
            .Where(x => x.ClubId == clubId && x.DisciplineId == disciplineId && x.Provider == gateway.Provider && x.Status == CheckoutStatuses.Approved
                && x.PaymentId != null);
        if (request.Mode == RunModes.DateRange)
        {
            var from = new DateTimeOffset(request.From!.Value.ToDateTime(TimeOnly.MinValue), ReconciliationCalendar.Offset);
            var to = new DateTimeOffset(request.To!.Value.AddDays(1).ToDateTime(TimeOnly.MinValue), ReconciliationCalendar.Offset);
            query = query.Where(x => x.ResolvedAt >= from && x.ResolvedAt < to);
        }
        else if (request.Mode == RunModes.Operation)
        {
            var operation = request.Operation!.Trim();
            var byId = Guid.TryParse(operation, out var id) ? id : (Guid?)null;
            var byReference = CheckoutReference.TryParse(operation, out var refClub, out var refCheckout) && refClub == clubId ? refCheckout : (Guid?)null;
            query = query.Where(x => x.Id == byId || x.Id == byReference || x.PaymentId == byId || x.ProviderPaymentId == operation
                || x.ProviderReference == operation);
        }
        var checkouts = await query.OrderBy(x => x.ResolvedAt).Take(MaxOperationsPerRun * 2).ToListAsync(ct);
        var connectionIds = checkouts.Where(x => x.ConnectionId != null).Select(x => x.ConnectionId!.Value).Distinct().ToList();
        var recipients = await payments.Connections.AsNoTracking().IgnoreQueryFilters().Where(x => connectionIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.SellerAccountId, ct);
        await read.CommitAsync(ct);
        return checkouts.Where(x => !finished.Contains(x.Id)).Take(MaxOperationsPerRun)
            .Select(x => new CandidateCheckout(x.Id, x.DisciplineId, x.PaymentId!.Value, x.Provider, x.ConnectionId,
                x.ConnectionId is { } c ? recipients.GetValueOrDefault(c) : null, x.ResolvedAt ?? x.CreatedAt, x.Total, x.ServiceCharge, x.FeesTotal, x.Currency,
                x.ProviderPaymentId)).ToList();
    }

    private async Task<(Guid Id, Guid DisciplineId)?> FindOperationAsync(Guid clubId, Guid? disciplineId, string operation, CancellationToken ct)
    {
        var candidates = await CandidatesForOperationAsync(clubId, disciplineId, operation, ct);
        return candidates.Count == 1 ? candidates[0] : null;
    }

    private async Task<List<(Guid Id, Guid DisciplineId)>> CandidatesForOperationAsync(Guid clubId, Guid? disciplineId, string operation, CancellationToken ct)
    {
        var byId = Guid.TryParse(operation, out var id) ? id : (Guid?)null;
        var byReference = CheckoutReference.TryParse(operation, out var refClub, out var refCheckout) && refClub == clubId ? refCheckout : (Guid?)null;
        await using var read = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
        var rows = await payments.Checkouts.AsNoTracking().IgnoreQueryFilters()
            .Where(x => x.ClubId == clubId && (disciplineId == null || x.DisciplineId == disciplineId) && x.Status == CheckoutStatuses.Approved
                && (x.Id == byId || x.Id == byReference || x.PaymentId == byId || x.ProviderPaymentId == operation || x.ProviderReference == operation))
            .Select(x => new { x.Id, x.DisciplineId }).Take(2).ToListAsync(ct);
        await read.CommitAsync(ct);
        return rows.Select(x => (x.Id, x.DisciplineId)).ToList();
    }

    /// <summary>Disciplinas del club con cobros online aprobados.</summary>
    public async Task<List<Guid>> DisciplinesWithOnlinePaymentsAsync(Guid clubId, CancellationToken ct)
    {
        await using var read = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, clubId, null, ct);
        var ids = await payments.Checkouts.AsNoTracking().IgnoreQueryFilters()
            .Where(x => x.ClubId == clubId && x.Provider == gateway.Provider && x.Status == CheckoutStatuses.Approved)
            .Select(x => x.DisciplineId).Distinct().ToListAsync(ct);
        var late = await payments.Discrepancies.AsNoTracking().IgnoreQueryFilters().Where(x => x.ClubId == clubId).Select(x => x.DisciplineId).Distinct()
            .ToListAsync(ct);
        await read.CommitAsync(ct);
        return ids.Union(late).OrderBy(x => x).ToList();
    }

    // ---------------------------------------------------------------- Revisión y resolución (SPEC-009, E11)

    public async Task<DifferenceOutcome> StartReviewAsync(Guid clubId, Guid disciplineId, Guid id, ReconciliationActor actor, CancellationToken ct) =>
        await ChangeAsync(clubId, disciplineId, id, actor, "reconciliation.difference.review_started", difference =>
        {
            if (difference.Status != DifferenceStatuses.Detected) return Task.FromResult(DifferenceFailure.InvalidTransition);
            difference.Status = DifferenceStatuses.InReview; difference.ReviewStartedBy = actor.Id; difference.ReviewStartedAt = clock.GetUtcNow();
            return Task.FromResult(DifferenceFailure.None);
        }, ct);

    public async Task<DifferenceOutcome> ResolveAsync(Guid clubId, Guid disciplineId, Guid id, Guid? typeId, string? reason, ReconciliationActor actor,
        CancellationToken ct)
    {
        reason = reason?.Trim();
        if (typeId is null) return new(DifferenceFailure.TypeRequired, null);
        if (reason is not { Length: >= 3 and <= 2000 }) return new(DifferenceFailure.ReasonRequired, null);
        var type = await db.ResolutionTypes.AsNoTracking().SingleOrDefaultAsync(x => x.Id == typeId, ct);
        if (type is null || !type.IsActive) return new(DifferenceFailure.TypeInactive, null);
        var outcome = await ChangeAsync(clubId, disciplineId, id, actor, "reconciliation.difference.resolved", difference =>
        {
            if (difference.Status != DifferenceStatuses.InReview) return Task.FromResult(DifferenceFailure.InvalidTransition);
            difference.Status = DifferenceStatuses.Resolved; difference.ResolutionTypeId = type.Id; difference.ResolutionTypeName = type.Name;
            difference.ResolutionTypeDescription = type.Description; difference.ResolutionReason = reason; difference.ResolvedBy = actor.Id;
            difference.ResolvedRole = actor.Role; difference.ResolvedAt = clock.GetUtcNow();
            return Task.FromResult(DifferenceFailure.None);
        }, ct);
        // AC-010-05: al resolver, la alerta sale de la vista activa si ya no quedan diferencias vencidas de la disciplina.
        if (outcome.Failure == DifferenceFailure.None) await ResolveOverdueIfClearAsync(clubId, disciplineId, outcome.Difference!.Provider, ct);
        return outcome;
    }

    /// <summary>E11: sólo el superadministrador reabre una resuelta, con motivo. La reapertura crea un registro nuevo y conserva el anterior.</summary>
    public async Task<DifferenceOutcome> ReopenAsync(Guid clubId, Guid id, string? reason, ReconciliationActor actor, CancellationToken ct)
    {
        reason = reason?.Trim();
        if (reason is not { Length: >= 10 and <= 2000 }) return new(DifferenceFailure.ReasonRequired, null);
        try
        {
            return await InScopeAsync(clubId, null, async () =>
            {
                var old = await db.Differences.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.Id == id && x.ClubId == clubId, ct);
                if (old is null) return new DifferenceOutcome(DifferenceFailure.NotFound, null);
                if (old.Status != DifferenceStatuses.Resolved) return new DifferenceOutcome(DifferenceFailure.InvalidTransition, null);
                if (old.ReopenedById is not null) return new DifferenceOutcome(DifferenceFailure.AlreadyReopened, null);
                var now = clock.GetUtcNow();
                var reopened = new ReconciliationDifference
                {
                    Id = Guid.NewGuid(), ClubId = old.ClubId, DisciplineId = old.DisciplineId, Provider = old.Provider, Kind = old.Kind, CheckoutId = old.CheckoutId,
                    PaymentId = old.PaymentId, SettlementId = old.SettlementId, OperationReference = old.OperationReference, Recipient = old.Recipient,
                    ExpectedAmount = old.ExpectedAmount, SettledAmount = old.SettledAmount, DifferenceAmount = old.DifferenceAmount, Fingerprint = old.Fingerprint,
                    Detail = old.Detail, Status = DifferenceStatuses.Detected, DetectedAt = now, LastSeenAt = now, ReopenedFromId = old.Id, ReopenReason = reason,
                    ReopenedBy = actor.Id,
                };
                db.Differences.Add(reopened);
                await db.SaveChangesAsync(ct);
                old.ReopenedById = reopened.Id; old.Version++;
                db.AuditEvents.Add(Audit(clubId, old.DisciplineId, actor, "reconciliation.difference.reopened", "ReconciliationDifference", old.Id.ToString(),
                    new { old.Status, old.ResolutionTypeName, old.ResolutionReason }, new { ReopenedById = reopened.Id, Reason = reason }));
                await db.SaveChangesAsync(ct);
                return new DifferenceOutcome(DifferenceFailure.None, reopened);
            }, ct);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return new(DifferenceFailure.OpenDifferenceExists, null);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    private async Task<DifferenceOutcome> ChangeAsync(Guid clubId, Guid disciplineId, Guid id, ReconciliationActor actor, string action,
        Func<ReconciliationDifference, Task<DifferenceFailure>> change, CancellationToken ct)
    {
        try
        {
            return await InScopeAsync(clubId, disciplineId, async () =>
            {
                var difference = await db.Differences.FromSqlInterpolated($"SELECT * FROM reconciliation.differences WHERE \"Id\" = {id} FOR UPDATE")
                    .IgnoreQueryFilters().SingleOrDefaultAsync(ct);
                if (difference is null || difference.ClubId != clubId || difference.DisciplineId != disciplineId) return new DifferenceOutcome(DifferenceFailure.NotFound, null);
                var before = new { difference.Status };
                var failure = await change(difference);
                if (failure != DifferenceFailure.None) return new DifferenceOutcome(failure, null);
                difference.Version++;
                db.AuditEvents.Add(Audit(clubId, disciplineId, actor, action, "ReconciliationDifference", difference.Id.ToString(), before,
                    new { difference.Status, difference.ResolutionTypeName, difference.ResolutionReason }));
                await db.SaveChangesAsync(ct);
                return new DifferenceOutcome(DifferenceFailure.None, difference);
            }, ct);
        }
        finally
        {
            db.ChangeTracker.Clear();
        }
    }

    // ---------------------------------------------------------------- Alertas por plazo (SPEC-010, E12)

    /// <summary>
    /// Diferencias sin resolver cuyo plazo en días calendario de Buenos Aires se cumplió: se marcan una sola vez y se agrupan en un incidente por
    /// disciplina y proveedor (E13). Nunca cambian el estado de la diferencia ni el pago. Sin correo.
    /// </summary>
    public async Task<int> AlertOverdueAsync(Guid clubId, int alertDays, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var groups = await InScopeAsync(clubId, null, async () =>
        {
            var open = await db.Differences.IgnoreQueryFilters()
                .Where(x => x.ClubId == clubId && x.Status != DifferenceStatuses.Resolved && x.AlertedAt == null).ToListAsync(ct);
            var due = open.Where(x => ReconciliationCalendar.DaysSince(x.DetectedAt, now) >= alertDays).ToList();
            foreach (var d in due) { d.AlertedAt = now; d.Version++; }
            await db.SaveChangesAsync(ct);
            return due.GroupBy(x => (x.DisciplineId, x.Provider)).Select(g => (g.Key.DisciplineId, g.Key.Provider, Count: g.Count())).ToList();
        }, ct);
        db.ChangeTracker.Clear();
        foreach (var (disciplineId, provider, count) in groups)
        {
            var pending = await InScopeAsync(clubId, disciplineId, () => db.Differences.IgnoreQueryFilters().CountAsync(x => x.ClubId == clubId
                && x.DisciplineId == disciplineId && x.Provider == provider && x.Status != DifferenceStatuses.Resolved && x.AlertedAt != null, ct), ct);
            await incidents.RaiseAsync(clubId, disciplineId, provider, IncidentTypes.ReconciliationOverdue, "Diferencias de conciliación vencidas",
                $"{pending} diferencias de conciliación siguen sin resolver después de {alertDays} días. Revisalas en Conciliación.", ct);
        }
        return groups.Sum(x => x.Count);
    }

    private async Task ResolveOverdueIfClearAsync(Guid clubId, Guid disciplineId, string provider, CancellationToken ct)
    {
        var remaining = await InScopeAsync(clubId, disciplineId, () => db.Differences.IgnoreQueryFilters().CountAsync(x => x.ClubId == clubId
            && x.DisciplineId == disciplineId && x.Provider == provider && x.Status != DifferenceStatuses.Resolved && x.AlertedAt != null, ct), ct);
        if (remaining == 0)
            await incidents.ResolveAsync(clubId, disciplineId, provider, IncidentTypes.ReconciliationOverdue, IncidentResolutionSources.Automatic, null,
                "differences_resolved", ct);
    }

    // ---------------------------------------------------------------- Infraestructura

    private async Task<T> InScopeAsync<T>(Guid clubId, Guid? disciplineId, Func<Task<T>> work, CancellationToken ct)
    {
        var owns = db.Database.CurrentTransaction is null;
        if (owns) await db.Database.BeginTransactionAsync(ct);
        try
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
            var discipline = disciplineId?.ToString() ?? string.Empty;
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {discipline}, true)", ct);
            var result = await work();
            if (owns) await db.Database.CommitTransactionAsync(ct);
            return result;
        }
        catch
        {
            if (owns && db.Database.CurrentTransaction is not null) await db.Database.RollbackTransactionAsync(CancellationToken.None);
            throw;
        }
    }

    private async Task RecordItemAsync(ReconciliationRun run, Guid checkoutId, string outcome, string? detail, CancellationToken ct)
    {
        await InScopeAsync(run.ClubId, run.DisciplineId, async () =>
        {
            db.RunItems.Add(Item(run, checkoutId, outcome, detail, clock.GetUtcNow()));
            await db.Settlements.IgnoreQueryFilters().Where(x => x.CheckoutId == checkoutId)
                .ExecuteUpdateAsync(x => x.SetProperty(s => s.LastError, detail == null ? null : Cut(detail, 200)), ct);
            await db.SaveChangesAsync(ct);
            return true;
        }, ct);
        db.ChangeTracker.Clear();
    }

    private static ReconciliationRunItem Item(ReconciliationRun run, Guid checkoutId, string outcome, string? detail, DateTimeOffset at) => new()
    {
        Id = Guid.NewGuid(), RunId = run.Id, ClubId = run.ClubId, DisciplineId = run.DisciplineId, CheckoutId = checkoutId, Outcome = outcome,
        Detail = detail is null ? null : Cut(detail, 200), CheckedAt = at,
    };

    private ReconciliationAuditEvent Audit(Guid clubId, Guid? disciplineId, ReconciliationActor actor, string action, string resourceType,
        string resourceId, object? before, object? after) => new()
    {
        Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, Action = action, ActorId = actor.Id, ActorRole = actor.Role,
        ResourceType = resourceType, ResourceId = resourceId, Before = before is null ? null : JsonSerializer.Serialize(before, Json),
        After = after is null ? null : JsonSerializer.Serialize(after, Json), CorrelationId = actor.CorrelationId, OccurredAt = clock.GetUtcNow(),
    };

    /// <summary>E12: incompatibles = dos ejecuciones sobre la misma disciplina. El bloqueo vive en una conexión propia y se libera al terminar.</summary>
    private static async Task<bool> TryLockAsync(NpgsqlConnection connection, Guid disciplineId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("SELECT pg_try_advisory_lock(hashtextextended('reconciliation:' || @d, 0))", connection);
        command.Parameters.AddWithValue("d", disciplineId.ToString());
        return (bool)(await command.ExecuteScalarAsync(ct))!;
    }

    private static async Task UnlockAsync(NpgsqlConnection connection, Guid disciplineId, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("SELECT pg_advisory_unlock(hashtextextended('reconciliation:' || @d, 0))", connection);
        command.Parameters.AddWithValue("d", disciplineId.ToString());
        await command.ExecuteScalarAsync(ct);
    }

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];

    [LoggerMessage(Level = LogLevel.Error, Message = "Reconciliation run {RunId} failed.")]
    private static partial void LogRunFailed(ILogger logger, Guid runId, Exception exception);
}
