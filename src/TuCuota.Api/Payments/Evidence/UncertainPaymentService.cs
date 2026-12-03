using Microsoft.EntityFrameworkCore;
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Payments.Gateway;
using TuCuota.Modules.Payments.Persistence;

namespace TuCuota.Api.Payments.Evidence;

public sealed record UncertainCase(OnlineCheckout Checkout, List<OnlineCheckoutItem> Items, List<FinancialEvidence> Evidence, UncertainResolution? Resolution,
    List<PaymentDiscrepancy> Discrepancies);

public enum ResolutionFailure
{
    None, NotFound, NotUncertain, JustificationRequired, EvidenceRequired, EvidenceInvalid, ReferenceMismatch, OfficialPaymentConfirmed, GatewayUnavailable,
}

public sealed record ResolutionResult(ResolutionFailure Failure, UncertainResolution? Resolution);

/// <summary>
/// R6.6 — Pagos inciertos (SPEC-019; E8–E9). Un pago incierto mantiene sus cuotas protegidas y se sigue consultando. Superado el plazo del
/// proveedor (48 h) se avisa una sola vez, sin cambiar nada. Sólo el superadministrador puede liberarlo como impago, con justificación y
/// evidencia externa que identifique la operación, y nunca si la pasarela confirma un cobro.
/// </summary>
public sealed partial class UncertainPaymentService(PaymentsDbContext payments, IPaymentGateway gateway, GatewayConnectionService connections,
    PaymentsNotices notices, TimeProvider clock, ILogger<UncertainPaymentService> logger)
{
    public static readonly IReadOnlySet<string> Statuses = new HashSet<string>(StringComparer.Ordinal) { CheckoutStatuses.Uncertain, CheckoutStatuses.Released };

    /// <summary>Casos inciertos o resueltos de un club; con disciplina, sólo los de esa disciplina.</summary>
    public async Task<List<UncertainCase>> ListAsync(Guid clubId, Guid? disciplineId, CancellationToken ct)
    {
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
        var checkouts = await payments.Checkouts.AsNoTracking().IgnoreQueryFilters()
            .Where(x => x.ClubId == clubId && (disciplineId == null || x.DisciplineId == disciplineId) && (x.Status == CheckoutStatuses.Uncertain || x.Status == CheckoutStatuses.Released))
            .OrderBy(x => x.CreatedAt).ToListAsync(ct);
        var ids = checkouts.Select(x => x.Id).ToList();
        var items = await payments.CheckoutItems.AsNoTracking().IgnoreQueryFilters().Where(x => ids.Contains(x.CheckoutId)).ToListAsync(ct);
        var evidence = await payments.Evidence.AsNoTracking().IgnoreQueryFilters().Where(x => ids.Contains(x.CheckoutId))
            .OrderBy(x => x.UploadedAt).ThenBy(x => x.Version).ToListAsync(ct);
        var resolutions = await payments.UncertainResolutions.AsNoTracking().IgnoreQueryFilters().Where(x => ids.Contains(x.CheckoutId)).ToListAsync(ct);
        var discrepancies = await payments.Discrepancies.AsNoTracking().IgnoreQueryFilters().Where(x => ids.Contains(x.CheckoutId))
            .OrderBy(x => x.DetectedAt).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return checkouts.Select(c => new UncertainCase(c, items.Where(i => i.CheckoutId == c.Id).OrderBy(i => i.Period).ToList(),
            evidence.Where(e => e.CheckoutId == c.Id).ToList(), resolutions.SingleOrDefault(r => r.CheckoutId == c.Id),
            discrepancies.Where(d => d.CheckoutId == c.Id).ToList())).ToList();
    }

    public async Task<ResolutionResult> ResolveAsUnpaidAsync(Guid clubId, Guid disciplineId, Guid checkoutId, string? justification, string? operationReference,
        IReadOnlyCollection<Guid>? evidenceIds, PaymentsActor actor, CancellationToken ct)
    {
        justification = justification?.Trim(); operationReference = operationReference?.Trim();
        if (justification is not { Length: >= 20 and <= 2000 }) return new(ResolutionFailure.JustificationRequired, null);
        var chosen = (evidenceIds ?? []).Distinct().ToArray();
        if (chosen.Length == 0) return new(ResolutionFailure.EvidenceRequired, null);

        OnlineCheckout? checkout; List<FinancialEvidence> evidence;
        await using (var read = await payments.Database.BeginTransactionAsync(ct))
        {
            await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
            checkout = await payments.Checkouts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == checkoutId, ct);
            evidence = await payments.Evidence.AsNoTracking().Where(x => chosen.Contains(x.Id)).ToListAsync(ct);
            await read.CommitAsync(ct);
        }
        if (checkout is null) return new(ResolutionFailure.NotFound, null);
        if (checkout.Status != CheckoutStatuses.Uncertain) return new(ResolutionFailure.NotUncertain, null);
        // E9: evidencia externa vigente de esta operación; una declaración del administrador no es un tipo aceptado.
        if (evidence.Count != chosen.Length || evidence.Any(e => e.CheckoutId != checkoutId || e.ReplacedAt is not null || e.FileDeletedAt is not null
                || !EvidenceKinds.All.Contains(e.Kind)))
            return new(ResolutionFailure.EvidenceInvalid, null);
        // La evidencia debe identificar la operación: el superadministrador indica la referencia que figura en ella.
        var references = new[] { CheckoutReference.Format(checkout.ClubId, checkout.Id), checkout.ProviderReference, checkout.ProviderPaymentId }
            .Where(x => !string.IsNullOrEmpty(x));
        if (operationReference is null || !references.Contains(operationReference, StringComparer.Ordinal))
            return new(ResolutionFailure.ReferenceMismatch, null);

        // Se prioriza la confirmación oficial: se consulta a la pasarela justo antes de resolver.
        GatewayCheckoutStatus status;
        try
        {
            var token = checkout.ConnectionId is { } connectionId ? await connections.GetTokenAsync(clubId, disciplineId, connectionId, ct) : null;
            if (token is null || checkout.ProviderReference is null) return new(ResolutionFailure.GatewayUnavailable, null);
            status = await gateway.GetCheckoutStatusAsync(checkout.ProviderReference, token, ct);
        }
        catch (Exception exception) when (exception is GatewayUnavailableException or GatewayAuthorizationException or HttpRequestException
            or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new(ResolutionFailure.GatewayUnavailable, null);
        }
        if (status.State == GatewayPaymentState.Approved && status.PaidAmount is > 0)
        {
            await AuditAsync(clubId, disciplineId, actor, "payment.uncertain.resolution_rejected", checkoutId,
                new { Reason = "official_payment_confirmed", status.ProviderPaymentId, status.PaidAmount }, "rejected", ct);
            return new(ResolutionFailure.OfficialPaymentConfirmed, null);
        }

        var now = clock.GetUtcNow();
        UncertainResolution resolution;
        await using (var transaction = await payments.Database.BeginTransactionAsync(ct))
        {
            await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
            var locked = await payments.Checkouts.FromSqlInterpolated($"SELECT * FROM payments.checkouts WHERE \"Id\" = {checkoutId} FOR UPDATE").SingleAsync(ct);
            var stillCurrent = await payments.Evidence.CountAsync(x => chosen.Contains(x.Id) && x.ReplacedAt == null && x.FileDeletedAt == null, ct);
            if (locked.Status != CheckoutStatuses.Uncertain || stillCurrent != chosen.Length)
            {
                await transaction.RollbackAsync(ct);
                return new(locked.Status != CheckoutStatuses.Uncertain ? ResolutionFailure.NotUncertain : ResolutionFailure.EvidenceInvalid, null);
            }
            var feeIds = await payments.CheckoutItems.Where(x => x.CheckoutId == checkoutId).Select(x => x.FeeId).ToArrayAsync(ct);
            resolution = new UncertainResolution
            {
                Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, CheckoutId = checkoutId, Provider = locked.Provider,
                OperationReference = operationReference, Justification = justification, EvidenceIds = chosen, FeeIds = feeIds,
                ProviderStateAtResolution = $"{status.State}:{status.Detail}"[..Math.Min(100, $"{status.State}:{status.Detail}".Length)],
                ResolvedBy = actor.Id, SessionId = actor.SessionId, ResolvedAt = now,
            };
            var previous = new { locked.Status };
            // SPEC-019: se conserva el intento original; no se crea otro checkout. Las cuotas vuelven a estar disponibles.
            locked.Status = CheckoutStatuses.Released; locked.StatusDetail = "released_by_exceptional_resolution"; locked.ResolvedAt = now;
            locked.LastSyncedAt = now; locked.LastSyncError = null; locked.Version++;
            await payments.CheckoutItems.Where(x => x.CheckoutId == checkoutId && x.HoldActive).ExecuteUpdateAsync(x => x.SetProperty(i => i.HoldActive, false), ct);
            payments.UncertainResolutions.Add(resolution);
            payments.AuditEvents.Add(EvidenceService.Audit(clubId, disciplineId, actor, "payment.checkout.released", "OnlineCheckout", checkoutId.ToString(),
                previous, new
                {
                    locked.Status, ResolutionId = resolution.Id, resolution.Provider, resolution.OperationReference, resolution.Justification,
                    resolution.EvidenceIds, resolution.FeeIds, resolution.ProviderStateAtResolution,
                }));
            await payments.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            payments.ChangeTracker.Clear();
        }
        LogReleased(logger, checkoutId, actor.Id);
        await notices.NotifyDisciplineAsync(clubId, disciplineId, "payment.uncertain.released", "Pago incierto resuelto",
            $"El superadministrador resolvió como impago un pago online incierto de {resolution.FeeIds.Length} cuota(s) con evidencia de {resolution.Provider}. " +
            "Las cuotas vuelven a estar disponibles para pagarse.", ct);
        return new(ResolutionFailure.None, resolution);
    }

    /// <summary>E8: avisa una sola vez por cada pago incierto que superó el plazo de su proveedor; no cambia estados ni libera cuotas.</summary>
    public async Task<int> AlertOverdueAsync(Guid clubId, int alertHours, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var threshold = now.AddHours(-alertHours);
        List<OnlineCheckout> overdue;
        await using (var transaction = await payments.Database.BeginTransactionAsync(ct))
        {
            await OnlineCheckoutService.ScopeAsync(payments, clubId, null, ct);
            overdue = await payments.Checkouts.FromSqlInterpolated($"""
                SELECT * FROM payments.checkouts WHERE "Status" = 'Uncertain' AND "Provider" = {gateway.Provider} AND "UncertainAlertedAt" IS NULL
                AND COALESCE("UncertainSince", "LastSyncedAt", "CreatedAt") <= {threshold} FOR UPDATE SKIP LOCKED
                """).ToListAsync(ct);
            foreach (var checkout in overdue)
            {
                checkout.UncertainAlertedAt = now;
                payments.AuditEvents.Add(EvidenceService.Audit(checkout.ClubId, checkout.DisciplineId,
                    new PaymentsActor($"system:{gateway.Provider}", "gateway", null, $"uncertain-alert:{checkout.Id:N}"), "payment.uncertain.overdue",
                    "OnlineCheckout", checkout.Id.ToString(), null, new { checkout.UncertainSince, AlertHours = alertHours, checkout.StatusDetail }));
            }
            await payments.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            payments.ChangeTracker.Clear();
        }
        foreach (var checkout in overdue)
            await notices.NotifyDisciplineAsync(checkout.ClubId, checkout.DisciplineId, "payment.uncertain.overdue", "Pago online incierto sin resolver",
                $"Un pago online de {checkout.Total:N2} {checkout.Currency} sigue sin un resultado confirmado después de {alertHours} horas. Las cuotas siguen " +
                "protegidas y la consulta continúa. Podés aportar evidencia del proveedor desde TuCuota; sólo el superadministrador puede resolverlo.", ct);
        return overdue.Count;
    }

    private async Task AuditAsync(Guid clubId, Guid disciplineId, PaymentsActor actor, string action, Guid checkoutId, object values, string result,
        CancellationToken ct)
    {
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
        payments.AuditEvents.Add(EvidenceService.Audit(clubId, disciplineId, actor, action, "OnlineCheckout", checkoutId.ToString(), null, values, result));
        await payments.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        payments.ChangeTracker.Clear();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Uncertain checkout {CheckoutId} released as unpaid by {Actor}.")]
    private static partial void LogReleased(ILogger logger, Guid checkoutId, string actor);
}
