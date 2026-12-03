using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Payments.Gateway;
using TuCuota.Modules.Payments.Persistence;

namespace TuCuota.Api.Payments;

public sealed record GatewayProcessorRun(int InboxProcessed, int InboxIgnored, int InboxRetried, int Swept, int OutboxDispatched, int OutboxRetried, int TokensRenewed = 0,
    int ConnectionsChecked = 0, int UncertainAlerted = 0, int EvidenceFilesDeleted = 0, int ReconciledDisciplines = 0, int DifferencesAlerted = 0);

/// <summary>
/// R6.2 — Procesa notificaciones del inbox, consulta checkouts abiertos que nadie consultó (barrido) y despacha el outbox.
/// Corre en el proceso de la API porque comparte la pasarela y la orquestación de R6.1; las filas se toman con
/// <c>FOR UPDATE SKIP LOCKED</c>, así que varias instancias no procesan lo mismo, y la consulta autoritativa es idempotente.
/// </summary>
public sealed partial class GatewayProcessor(IServiceScopeFactory scopes, IPaymentGateway gateway, TimeProvider clock, IOptions<OnlineCheckoutOptions> options,
    ExternalPaymentNotifications notifications, ILogger<GatewayProcessor> logger)
{
    private const int BatchSize = 20;
    private OnlineCheckoutOptions Options => options.Value;

    public async Task<GatewayProcessorRun> RunOnceAsync(CancellationToken ct)
    {
        var (processed, ignored, retried) = await ProcessInboxAsync(ct);
        var swept = await SweepAsync(ct);
        var (dispatched, outboxRetried) = await DispatchOutboxAsync(ct);
        var (renewed, checkedConnections) = await RenewConnectionsAsync(ct);
        var (alerted, deleted) = await UncertainAndRetentionAsync(ct);
        var (reconciled, differencesAlerted) = await ReconcileAsync(ct);
        return new GatewayProcessorRun(processed, ignored, retried, swept, dispatched, outboxRetried, renewed, checkedConnections, alerted, deleted,
            reconciled, differencesAlerted);
    }

    /// <summary>
    /// R6.7 (E12): conciliación automática en cada horario programado y alertas de diferencias vencidas (días calendario de Buenos Aires).
    /// </summary>
    private async Task<(int Reconciled, int Alerted)> ReconcileAsync(CancellationToken ct)
    {
        DateTimeOffset? slot; int alertDays;
        await using (var global = scopes.CreateAsyncScope())
        {
            var service = global.ServiceProvider.GetRequiredService<Reconciliation.ReconciliationService>();
            alertDays = (await service.SettingAsync(ct)).AlertDays;
            slot = await service.ClaimScheduleAsync(ct);
        }
        int disciplines = 0, failures = 0, alerted = 0;
        foreach (var clubId in await ClubsAsync(ct))
        {
            if (slot is { } scheduled)
            {
                await using var scope = scopes.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<TenantContext>().SetClub(clubId);
                var (d, f) = await scope.ServiceProvider.GetRequiredService<Reconciliation.ReconciliationService>().RunScheduledClubAsync(clubId, scheduled, ct);
                disciplines += d; failures += f;
            }
            await using (var scope = scopes.CreateAsyncScope())
            {
                scope.ServiceProvider.GetRequiredService<TenantContext>().SetClub(clubId);
                alerted += await scope.ServiceProvider.GetRequiredService<Reconciliation.ReconciliationService>().AlertOverdueAsync(clubId, alertDays, ct);
            }
        }
        if (slot is { } finished)
        {
            await using var global = scopes.CreateAsyncScope();
            await global.ServiceProvider.GetRequiredService<Reconciliation.ReconciliationService>().FinishScheduleAsync(finished, disciplines, failures, ct);
        }
        return (disciplines, alerted);
    }

    /// <summary>
    /// R6.6: avisa los pagos inciertos que superaron el plazo del proveedor (E8) y aplica la retención de evidencia (E10) cuando hay un
    /// repositorio de evidencia configurado.
    /// </summary>
    private async Task<(int Alerted, int Deleted)> UncertainAndRetentionAsync(CancellationToken ct)
    {
        int alerted = 0, deleted = 0;
        int alertHours; int? retentionYears = null;
        await using (var settings = scopes.CreateAsyncScope())
        {
            alertHours = (await settings.ServiceProvider.GetRequiredService<GatewayConnectionService>().ProviderSettingAsync(ct)).UncertainAlertHours;
            if (settings.ServiceProvider.GetService<Evidence.EvidenceService>() is { } evidence) retentionYears = (await evidence.RetentionAsync(ct)).Years;
        }
        foreach (var clubId in await ClubsAsync(ct))
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<TenantContext>().SetClub(clubId);
            alerted += await scope.ServiceProvider.GetRequiredService<Evidence.UncertainPaymentService>().AlertOverdueAsync(clubId, alertHours, ct);
            if (retentionYears is { } years)
                deleted += await scope.ServiceProvider.GetRequiredService<Evidence.EvidenceService>().ApplyRetentionAsync(clubId, years, ct);
        }
        return (alerted, deleted);
    }

    /// <summary>
    /// R6.3 (E6): renueva los tokens de cuentas receptoras que vencen dentro de 30 días. R6.5 (E7): después verifica, sin cobrar, las cuentas
    /// cuya última verificación superó el intervalo del proveedor.
    /// </summary>
    private async Task<(int Renewed, int Checked)> RenewConnectionsAsync(CancellationToken ct)
    {
        int renewed = 0, verified = 0;
        foreach (var clubId in await ClubsAsync(ct))
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<TenantContext>().SetClub(clubId);
            var service = scope.ServiceProvider.GetRequiredService<GatewayConnectionService>();
            renewed += await service.RenewDueAsync(clubId, ct);
            verified += await service.MonitorAsync(clubId, ct);
        }
        return (renewed, verified);
    }

    private async Task<List<Guid>> ClubsAsync(CancellationToken ct)
    {
        await using var discovery = scopes.CreateAsyncScope();
        return await discovery.ServiceProvider.GetRequiredService<AccessDbContext>().Clubs.IgnoreQueryFilters().Select(x => x.Id).ToListAsync(ct);
    }

    private async Task<(int Processed, int Ignored, int Retried)> ProcessInboxAsync(CancellationToken ct)
    {
        int processed = 0, ignored = 0, retried = 0;
        await using var scope = scopes.CreateAsyncScope();
        var payments = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        var now = clock.GetUtcNow();
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        var events = await payments.Inbox.FromSqlInterpolated($"""
            SELECT * FROM payments.gateway_inbox WHERE "Status" = 'Received' AND "Provider" = {gateway.Provider} AND "NextAttemptAt" <= {now}
            ORDER BY "ReceivedAt" LIMIT {BatchSize} FOR UPDATE SKIP LOCKED
            """).ToListAsync(ct);
        foreach (var item in events)
        {
            item.Attempts++;
            try
            {
                var (outcome, detail, checkout) = await HandleAsync(item, ct);
                item.LastError = detail;
                if (outcome == InboxStatuses.Received) { Retry(item, now); retried++; continue; }
                item.Status = outcome; item.ProcessedAt = clock.GetUtcNow(); item.CheckoutId = checkout?.Id; item.ClubId = checkout?.ClubId;
                if (outcome == InboxStatuses.Processed) processed++; else ignored++;
            }
            catch (Exception exception) when (exception is GatewayUnavailableException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                item.LastError = exception.GetType().Name; Retry(item, now); retried++;
            }
        }
        await payments.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (processed, ignored, retried);
    }

    /// <summary>El cuerpo del webhook sólo dice qué consultar: la referencia y el estado salen de la pasarela.</summary>
    private async Task<(string Outcome, string? Detail, OnlineCheckout? Checkout)> HandleAsync(GatewayInboxEvent item, CancellationToken ct)
    {
        if (!gateway.NotificationTopics.Contains(item.Type)) return (InboxStatuses.Ignored, "unsupported_topic", null);
        var reference = await gateway.FindExternalReferenceAsync(item.Type, item.ResourceId, ct);
        if (!CheckoutReference.TryParse(reference, out var clubId, out var checkoutId))
            return (InboxStatuses.Ignored, reference is null ? "unknown_payment" : "foreign_reference", null);
        await using var scope = scopes.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<OnlineCheckoutService>();
        var disciplineId = await service.FindDisciplineAsync(clubId, checkoutId, ct);
        var checkout = disciplineId is null ? null : await service.SyncAsync(clubId, disciplineId.Value, checkoutId, $"inbox:{item.Id:N}", ct);
        if (checkout is null) return (InboxStatuses.Ignored, "checkout_not_found", null);
        // Si la pasarela no respondió durante la consulta, el evento se reintenta.
        if (checkout.Status == CheckoutStatuses.Pending && checkout.LastSyncError is not null) return (InboxStatuses.Received, checkout.LastSyncError, checkout);
        return (InboxStatuses.Processed, null, checkout);
    }

    private void Retry(GatewayInboxEvent item, DateTimeOffset now)
    {
        if (item.Attempts >= Options.MaxAttempts) { item.Status = InboxStatuses.Failed; item.ProcessedAt = now; return; }
        item.NextAttemptAt = now + Backoff(item.Attempts);
    }

    private static TimeSpan Backoff(int attempts) => TimeSpan.FromSeconds(Math.Min(3600, 15 * Math.Pow(2, attempts - 1)));

    /// <summary>Consulta los checkouts abiertos que llevan un tiempo sin consultarse: cubre webhooks perdidos y vencimientos.</summary>
    private async Task<int> SweepAsync(CancellationToken ct)
    {
        var clubs = await ClubsAsync(ct);
        var threshold = clock.GetUtcNow().AddSeconds(-Options.SweepAfterSeconds);
        var swept = 0;
        foreach (var clubId in clubs)
        {
            List<(Guid Id, Guid DisciplineId)> due;
            await using (var scope = scopes.CreateAsyncScope())
            {
                scope.ServiceProvider.GetRequiredService<TenantContext>().SetClub(clubId);
                var payments = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
                await using var transaction = await payments.Database.BeginTransactionAsync(ct);
                await OnlineCheckoutService.ScopeAsync(payments, clubId, null, ct);
                due = (await payments.Checkouts.AsNoTracking()
                    .Where(x => x.Provider == gateway.Provider && (x.Status == CheckoutStatuses.Pending || x.Status == CheckoutStatuses.Created)
                        && (x.LastSyncedAt == null ? x.CreatedAt <= threshold : x.LastSyncedAt <= threshold))
                    .OrderBy(x => x.LastSyncedAt ?? x.CreatedAt).Take(BatchSize).Select(x => new { x.Id, x.DisciplineId }).ToListAsync(ct))
                    .Select(x => (x.Id, x.DisciplineId)).ToList();
                await transaction.CommitAsync(ct);
            }
            foreach (var (id, disciplineId) in due)
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<OnlineCheckoutService>().SyncAsync(clubId, disciplineId, id, $"sweep:{id:N}", ct);
                swept++;
            }
        }
        return swept;
    }

    private async Task<(int Dispatched, int Retried)> DispatchOutboxAsync(CancellationToken ct)
    {
        int dispatched = 0, retried = 0;
        await using var scope = scopes.CreateAsyncScope();
        var payments = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
        var now = clock.GetUtcNow();
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        var messages = await payments.Outbox.FromSqlInterpolated($"""
            SELECT * FROM payments.outbox WHERE "Status" = 'Pending' AND "NextAttemptAt" <= {now}
            ORDER BY "CreatedAt" LIMIT {BatchSize} FOR UPDATE SKIP LOCKED
            """).ToListAsync(ct);
        foreach (var message in messages)
        {
            message.Attempts++;
            try
            {
                if (message.Type == OutboxTypes.OnlinePaymentApproved) await NotifyApprovedAsync(message, ct);
                message.Status = OutboxStatuses.Dispatched; message.DispatchedAt = clock.GetUtcNow(); message.LastError = null; dispatched++;
            }
#pragma warning disable CA1031 // Un aviso fallido se reintenta; nunca afecta el pago ya confirmado.
            catch (Exception exception) when (!ct.IsCancellationRequested)
#pragma warning restore CA1031
            {
                LogOutboxFailure(logger, message.Id, exception);
                message.LastError = exception.GetType().Name; retried++;
                if (message.Attempts >= Options.MaxAttempts) message.Status = OutboxStatuses.Failed;
                else message.NextAttemptAt = now + Backoff(message.Attempts);
            }
        }
        await payments.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (dispatched, retried);
    }

    private async Task NotifyApprovedAsync(PaymentsOutboxMessage message, CancellationToken ct)
    {
        Payment payment; List<PaymentAllocation> allocations;
        await using (var scope = scopes.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<TenantContext>().SetDiscipline(message.ClubId, message.DisciplineId);
            var payments = scope.ServiceProvider.GetRequiredService<PaymentsDbContext>();
            await using var transaction = await payments.Database.BeginTransactionAsync(ct);
            await OnlineCheckoutService.ScopeAsync(payments, message.ClubId, message.DisciplineId, ct);
            payment = await payments.Payments.AsNoTracking().SingleAsync(x => x.Id == message.ResourceId, ct);
            allocations = await payments.Allocations.AsNoTracking().Where(x => x.PaymentId == payment.Id).ToListAsync(ct);
            await transaction.CommitAsync(ct);
        }
        await notifications.DeliverAsync(payment, allocations, ct);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Payments outbox message {MessageId} failed and will be retried.")]
    private static partial void LogOutboxFailure(ILogger logger, Guid messageId, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Gateway processor run failed.")]
    internal static partial void LogRunFailure(ILogger logger, Exception exception);
}

/// <summary>Ejecuta <see cref="GatewayProcessor"/> a intervalos. Se desactiva con <c>TuCuota:Payments:BackgroundProcessing = false</c>.</summary>
public sealed class GatewayProcessorService(GatewayProcessor processor, IOptions<OnlineCheckoutOptions> options, ILogger<GatewayProcessor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.BackgroundProcessing) return;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Clamp(options.Value.ProcessorIntervalSeconds, 5, 600)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try { await processor.RunOnceAsync(stoppingToken); }
#pragma warning disable CA1031 // Un ciclo fallido no detiene el procesamiento siguiente.
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
#pragma warning restore CA1031
            {
                GatewayProcessor.LogRunFailure(logger, exception);
            }
        }
    }
}
