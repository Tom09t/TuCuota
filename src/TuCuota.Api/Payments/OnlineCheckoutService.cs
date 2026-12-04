using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Billing.Services;
using TuCuota.Modules.Commercial.Persistence;
using TuCuota.Modules.Commercial.Services;
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Payments.Gateway;
using TuCuota.Modules.Payments.Persistence;

namespace TuCuota.Api.Payments;

public sealed class OnlineCheckoutOptions
{
    /// <summary>E3 (aprobada 2026-12-03): vigencia del checkout en la pasarela. Configurable; 60 minutos por defecto.</summary>
    public int CheckoutLifetimeMinutes { get; set; } = 60;
    /// <summary>Tiempo tras el cual un checkout que nunca obtuvo sesión de pasarela se da por fallido (no hubo forma de pagar).</summary>
    public int CreationTimeoutMinutes { get; set; } = 5;
    public string ReturnUrl { get; set; } = "/portal";
    /// <summary>Secreto de firma de webhooks del proveedor. Con el simulador, si falta, se usa el que genera el simulador.</summary>
    public string? WebhookSecret { get; set; }
    /// <summary>R6.2: procesamiento en segundo plano de inbox, barrido y outbox.</summary>
    public bool BackgroundProcessing { get; set; } = true;
    public int ProcessorIntervalSeconds { get; set; } = 15;
    /// <summary>Antigüedad mínima de la última consulta para que el barrido vuelva a consultar un checkout abierto.</summary>
    public int SweepAfterSeconds { get; set; } = 120;
    public int MaxAttempts { get; set; } = 10;
    /// <summary>R6.3: origen público para armar la URL de retorno OAuth. Si falta, se usa el de la solicitud.</summary>
    public string? PublicBaseUrl { get; set; }
    /// <summary>Pantalla de administración a la que vuelve el administrador tras vincular la cuenta.</summary>
    public string ConnectionReturnPath { get; set; } = "/cobros-online";
}

public enum CheckoutCreationFailure { None, FeeNotAvailable, MixedDisciplines, MixedCurrencies, FeeInCheckout, IdempotencyKeyReused, GatewayUnavailable, ConnectionUnavailable,
    ConnectionSuspended, ConnectionValidating, ProviderBlocked, QrNotConfigured, InvalidChannel }

public sealed record CheckoutCreationResult(CheckoutCreationFailure Failure, OnlineCheckout? Checkout, IReadOnlyList<OnlineCheckoutItem> Items, bool Replayed);

/// <summary>
/// R6.1 — Checkout online y máquina de estados (SPEC-004, SPEC-017, SPEC-019; E1–E3). Coordina Payments, Billing y Commercial en una única
/// transacción por cambio de estado (ADR-0010). La pasarela nunca se invoca con transacciones abiertas ni cuotas bloqueadas.
/// </summary>
public sealed partial class OnlineCheckoutService(IPaymentGateway gateway, GatewayConnectionService connections, BillingDbContext billing,
    PaymentsDbContext payments, CommercialDbContext commercial, TenantContext tenant, TimeProvider clock, Microsoft.Extensions.Options.IOptions<OnlineCheckoutOptions> options, ILogger<OnlineCheckoutService> logger,
    Evidence.PaymentsNotices notices)
{
    public const int MaxFees = 60;
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");
    private OnlineCheckoutOptions Options => options.Value;

    public string Provider => gateway.Provider;

    /// <summary>
    /// Congela importes, protege las cuotas y luego pide la sesión a la pasarela. Si la pasarela no responde, el checkout queda
    /// <see cref="CheckoutStatuses.Failed"/> y libera las cuotas: el responsable nunca recibió un enlace con el que pagar.
    /// </summary>
    public async Task<CheckoutCreationResult> CreateAsync(Guid clubId, Guid guardianId, IReadOnlyList<Fee> visibleFees, string idempotencyKey,
        string actorSessionId, string correlationId, CancellationToken ct, string channel = CheckoutChannels.Redirect)
    {
        if (!CheckoutChannels.All.Contains(channel)) return Fail(CheckoutCreationFailure.InvalidChannel);
        var feeIds = visibleFees.Select(x => x.Id).Distinct().OrderBy(x => x).ToArray();
        // El canal forma parte del pedido: repetir la clave con otro canal es otro pedido y se rechaza.
        var hash = Hash(feeIds, channel);
        if (visibleFees.Select(x => x.DisciplineId).Distinct().Count() != 1) return Fail(CheckoutCreationFailure.MixedDisciplines);
        var disciplineId = visibleFees[0].DisciplineId;
        tenant.SetDiscipline(clubId, disciplineId);
        var now = clock.GetUtcNow();
        var today = Today(now);
        // R6.3: sin cuenta receptora operativa la disciplina no inicia cobros online (SPEC-017). El reintento idempotente sí responde.
        // R6.5: también se frena por suspensión temporal, validación pendiente tras una reactivación o bloqueo operativo global (SPEC-018).
        var availability = await connections.AvailabilityAsync(clubId, disciplineId, ct);
        var active = availability.Connection;

        OnlineCheckout checkout; List<OnlineCheckoutItem> items;
        var connection = billing.Database.GetDbConnection();
        await billing.Database.OpenConnectionAsync(ct);
        try
        {
            await using var transaction = await billing.Database.BeginTransactionAsync(ct);
            payments.Database.SetDbConnection(connection);
            await payments.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);
            await ScopeAsync(billing, clubId, disciplineId, ct);

            var replay = await payments.Checkouts.AsNoTracking().SingleOrDefaultAsync(x => x.GuardianId == guardianId && x.IdempotencyKey == idempotencyKey, ct);
            if (replay is not null)
            {
                var replayItems = await payments.CheckoutItems.AsNoTracking().Where(x => x.CheckoutId == replay.Id).OrderBy(x => x.Period).ThenBy(x => x.FeeId).ToListAsync(ct);
                await transaction.RollbackAsync(ct);
                if (!string.Equals(replay.RequestHash, hash, StringComparison.Ordinal)) return Fail(CheckoutCreationFailure.IdempotencyKeyReused);
                return new(CheckoutCreationFailure.None, replay, replayItems, true);
            }
            if (active is null)
            {
                await transaction.RollbackAsync(ct);
                return Fail(availability.Reason switch
                {
                    "gateway_connection_suspended" => CheckoutCreationFailure.ConnectionSuspended,
                    "gateway_connection_validating" => CheckoutCreationFailure.ConnectionValidating,
                    "gateway_provider_blocked" => CheckoutCreationFailure.ProviderBlocked,
                    _ => CheckoutCreationFailure.ConnectionUnavailable,
                });
            }

            // Pago con QR (diseño aprobado por Tomi el 2026-12-04): sólo si la cuenta vigente tiene sucursal y caja dadas de alta.
            if (channel == CheckoutChannels.Qr && string.IsNullOrEmpty(active.QrPosExternalId))
            { await transaction.RollbackAsync(ct); return Fail(CheckoutCreationFailure.QrNotConfigured); }

            var locked = await new FeeSettlementService(billing).LockPendingAsync(feeIds, today, ct);
            if (!locked.Succeeded) { await transaction.RollbackAsync(ct); return Fail(CheckoutCreationFailure.FeeNotAvailable); }
            if (locked.Fees.Select(x => x.Currency).Distinct().Count() != 1) { await transaction.RollbackAsync(ct); return Fail(CheckoutCreationFailure.MixedCurrencies); }
            if (await payments.CheckoutItems.AnyAsync(x => feeIds.Contains(x.FeeId) && x.HoldActive, ct))
            { await transaction.RollbackAsync(ct); return Fail(CheckoutCreationFailure.FeeInCheckout); }

            var checkoutId = Guid.NewGuid();
            items = locked.Fees.Select(fee => new OnlineCheckoutItem
            {
                Id = Guid.NewGuid(), CheckoutId = checkoutId, ClubId = clubId, DisciplineId = disciplineId, FeeId = fee.FeeId, EnrollmentId = fee.EnrollmentId,
                Period = fee.Period, FeeAmount = fee.FeeAmount, LateCharge = fee.LateCharge, Amount = fee.TotalDue,
                ServiceCharge = ServiceChargePolicy.For(fee.TotalDue), HoldActive = true,
            }).ToList();
            var feesTotal = items.Sum(x => x.Amount); var serviceCharge = items.Sum(x => x.ServiceCharge);
            checkout = new OnlineCheckout
            {
                Id = checkoutId, ClubId = clubId, DisciplineId = disciplineId, GuardianId = guardianId, Provider = gateway.Provider,
                Status = CheckoutStatuses.Created, Channel = channel, Currency = locked.Fees[0].Currency, FeesTotal = feesTotal, ServiceCharge = serviceCharge,
                ServiceChargeRate = ServiceChargePolicy.Rate, Total = feesTotal + serviceCharge, PricedOn = today, CreatedAt = now,
                ExpiresAt = now.AddMinutes(Math.Clamp(Options.CheckoutLifetimeMinutes, 5, 24 * 60)), IdempotencyKey = idempotencyKey, RequestHash = hash,
                ConnectionId = active.Id,
            };
            payments.Checkouts.Add(checkout); payments.CheckoutItems.AddRange(items);
            payments.AuditEvents.Add(Audit(checkout, $"guardian:{guardianId}", "guardian", actorSessionId, correlationId, "payment.checkout.created", null,
                new { checkout.Status, checkout.Provider, checkout.Channel, checkout.FeesTotal, checkout.ServiceCharge, checkout.Total, checkout.ExpiresAt, FeeIds = feeIds }));
            await payments.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } unique)
        {
            payments.ChangeTracker.Clear();
            await payments.Database.UseTransactionAsync(null, ct);
            if (unique.ConstraintName == "ux_checkout_items_active_hold") return Fail(CheckoutCreationFailure.FeeInCheckout);
            var raced = await LoadReplayAsync(clubId, disciplineId, guardianId, idempotencyKey, ct);
            if (raced is null) return Fail(CheckoutCreationFailure.FeeInCheckout);
            if (!string.Equals(raced.RequestHash, hash, StringComparison.Ordinal)) return Fail(CheckoutCreationFailure.IdempotencyKeyReused);
            return new(CheckoutCreationFailure.None, raced, await ItemsAsync(raced.Id, ct), true);
        }
        finally
        {
            await DetachAsync(ct);
        }

        await OpenSessionAsync(checkout, items, active!.AccessToken, active.QrPosExternalId, correlationId, ct);
        return new(checkout.Status == CheckoutStatuses.Failed ? CheckoutCreationFailure.GatewayUnavailable : CheckoutCreationFailure.None, checkout, items, false);
    }

    private async Task OpenSessionAsync(OnlineCheckout checkout, IReadOnlyList<OnlineCheckoutItem> items, string sellerAccessToken, string? qrPosExternalId,
        string correlationId, CancellationToken ct)
    {
        GatewayCheckoutSession? session = null; string? error = null; var detail = "gateway_session_unavailable";
        try
        {
            session = await gateway.CreateCheckoutAsync(new GatewayCheckoutRequest(checkout.Id, checkout.ClubId, checkout.DisciplineId, CheckoutReference.Format(checkout.ClubId, checkout.Id),
                checkout.Currency, items.Select(x => new GatewayCheckoutItem(x.FeeId, $"Cuota {x.Period:yyyy-MM}", x.Amount + x.ServiceCharge)).ToList(),
                checkout.Total, checkout.ServiceCharge, checkout.ExpiresAt, $"checkout-{checkout.Id:N}", Options.ReturnUrl, sellerAccessToken,
                checkout.Channel, checkout.Channel == CheckoutChannels.Qr ? qrPosExternalId : null), ct);
        }
        catch (GatewayAuthorizationException exception)
        {
            // E6: la cuenta receptora dejó de autorizar a TuCuota; se bloquea hasta una nueva vinculación.
            error = exception.Message; detail = "gateway_connection_unauthorized";
            LogSessionFailed(logger, checkout.Id, error);
            await connections.BlockAsync(checkout.ClubId, checkout.DisciplineId, checkout.ConnectionId!.Value, "provider_authorization_rejected", correlationId, ct);
            tenant.SetDiscipline(checkout.ClubId, checkout.DisciplineId);
        }
        catch (Exception exception) when (exception is GatewayUnavailableException or HttpRequestException or TaskCanceledException)
        {
            error = exception is GatewayUnavailableException ? exception.Message : exception.GetType().Name;
            LogSessionFailed(logger, checkout.Id, error);
            // SPEC-018: un error real cuenta como falla temporal de la conexión; sólo la recurrencia la suspende (E7).
            await connections.RecordTemporaryFailureAsync(checkout.ClubId, checkout.DisciplineId, checkout.ConnectionId!.Value, error, correlationId, ct);
            tenant.SetDiscipline(checkout.ClubId, checkout.DisciplineId);
        }
        await TransitionAsync(checkout.Id, CheckoutStatuses.Created, session is null ? CheckoutStatuses.Failed : CheckoutStatuses.Pending, "system:gateway", "system", null,
            correlationId, c =>
            {
                c.ProviderReference = session?.ProviderReference; c.RedirectUrl = string.IsNullOrEmpty(session?.RedirectUrl) ? null : session.RedirectUrl;
                c.QrData = session?.QrData;
                c.StatusDetail = session is null ? detail : null; c.LastSyncError = error;
            }, ct);
        var current = await LoadAsync(checkout.ClubId, checkout.DisciplineId, checkout.Id, ct);
        if (current is not null)
        {
            checkout.Status = current.Status; checkout.ProviderReference = current.ProviderReference; checkout.RedirectUrl = current.RedirectUrl;
            checkout.QrData = current.QrData;
            checkout.StatusDetail = current.StatusDetail; checkout.ResolvedAt = current.ResolvedAt; checkout.Version = current.Version;
        }
    }

    /// <summary>
    /// Consulta autoritativa a la pasarela y aplicación idempotente del resultado (SPEC-019). Sólo una confirmación aprobada por el importe
    /// exacto cancela cuotas; cualquier contradicción deja el checkout incierto con las cuotas protegidas.
    /// </summary>
    public async Task<OnlineCheckout?> SyncAsync(Guid clubId, Guid disciplineId, Guid checkoutId, string correlationId, CancellationToken ct)
    {
        tenant.SetDiscipline(clubId, disciplineId);
        var checkout = await LoadAsync(clubId, disciplineId, checkoutId, ct);
        if (checkout is null) return null;
        var now = clock.GetUtcNow();
        if (checkout.Status == CheckoutStatuses.Created)
        {
            if (now - checkout.CreatedAt >= TimeSpan.FromMinutes(Options.CreationTimeoutMinutes))
                await TransitionAsync(checkout.Id, CheckoutStatuses.Created, CheckoutStatuses.Failed, "system:gateway", "system", null, correlationId,
                    c => c.StatusDetail = "gateway_session_not_created", ct);
            return await LoadAsync(clubId, disciplineId, checkoutId, ct);
        }
        if (checkout.Status == CheckoutStatuses.Released && checkout.ProviderReference is not null)
        {
            await CheckAfterReleaseAsync(checkout, correlationId, ct);
            return await LoadAsync(clubId, disciplineId, checkoutId, ct);
        }
        if (checkout.Status != CheckoutStatuses.Pending || checkout.ProviderReference is null) return checkout;

        GatewayCheckoutStatus status;
        // SPEC-017: un pago iniciado se consulta con la cuenta con la que se creó, aunque después se haya cambiado.
        var token = checkout.ConnectionId is { } connectionId ? await connections.GetTokenAsync(clubId, disciplineId, connectionId, ct) : null;
        if (token is null)
        {
            await RecordSyncErrorAsync(checkout.Id, "gateway_connection_missing", ct);
            return await LoadAsync(clubId, disciplineId, checkoutId, ct);
        }
        try { status = await gateway.GetCheckoutStatusAsync(checkout.ProviderReference, token, ct); }
        catch (GatewayAuthorizationException)
        {
            // Sin autorización no se puede concluir: el checkout sigue abierto y la conexión vigente, si es ésta, se bloquea (E6).
            await RecordSyncErrorAsync(checkout.Id, "gateway_authorization_rejected", ct);
            await connections.BlockAsync(clubId, disciplineId, checkout.ConnectionId!.Value, "provider_authorization_rejected", correlationId, ct);
            tenant.SetDiscipline(clubId, disciplineId);
            return await LoadAsync(clubId, disciplineId, checkoutId, ct);
        }
        catch (Exception exception) when (exception is GatewayUnavailableException or HttpRequestException or TaskCanceledException)
        {
            // Una falla externa nunca convierte el estado en definitivo (SPEC-010, SPEC-019).
            await RecordSyncErrorAsync(checkout.Id, exception is GatewayUnavailableException ? exception.Message : exception.GetType().Name, ct);
            return await LoadAsync(clubId, disciplineId, checkoutId, ct);
        }

        switch (status.State)
        {
            case GatewayPaymentState.Open or GatewayPaymentState.InProcess:
                await RecordSyncErrorAsync(checkout.Id, null, ct, status.ProviderPaymentId);
                break;
            case GatewayPaymentState.Rejected:
            case GatewayPaymentState.Expired:
            case GatewayPaymentState.Cancelled:
                var target = status.State switch
                {
                    GatewayPaymentState.Rejected => CheckoutStatuses.Rejected,
                    GatewayPaymentState.Expired => CheckoutStatuses.Expired,
                    _ => CheckoutStatuses.Cancelled,
                };
                await TransitionAsync(checkout.Id, CheckoutStatuses.Pending, target, $"system:{gateway.Provider}", "gateway", null, correlationId, c =>
                {
                    c.ProviderPaymentId = status.ProviderPaymentId ?? c.ProviderPaymentId; c.StatusDetail = status.Detail; c.LastSyncError = null;
                }, ct);
                break;
            case GatewayPaymentState.Approved:
                await ApproveAsync(checkout.Id, status, correlationId, ct);
                break;
        }
        return await LoadAsync(clubId, disciplineId, checkoutId, ct);
    }

    /// <summary>
    /// AC-019-16: un checkout liberado excepcionalmente se sigue consultando. Si el proveedor confirma un cobro, se registra una discrepancia y
    /// se señala la resolución; nunca se imputa automáticamente ni se cambia el estado.
    /// </summary>
    private async Task CheckAfterReleaseAsync(OnlineCheckout checkout, string correlationId, CancellationToken ct)
    {
        GatewayCheckoutStatus status;
        try
        {
            var token = checkout.ConnectionId is { } connectionId ? await connections.GetTokenAsync(checkout.ClubId, checkout.DisciplineId, connectionId, ct) : null;
            if (token is null) return;
            status = await gateway.GetCheckoutStatusAsync(checkout.ProviderReference!, token, ct);
        }
        catch (Exception exception) when (exception is GatewayUnavailableException or GatewayAuthorizationException or HttpRequestException or TaskCanceledException
            && !ct.IsCancellationRequested)
        {
            return;
        }
        tenant.SetDiscipline(checkout.ClubId, checkout.DisciplineId);
        var now = clock.GetUtcNow();
        var created = false;
        await using (var transaction = await payments.Database.BeginTransactionAsync(ct))
        {
            await ScopeAsync(payments, checkout.ClubId, checkout.DisciplineId, ct);
            await payments.Checkouts.Where(x => x.Id == checkout.Id && x.Status == CheckoutStatuses.Released)
                .ExecuteUpdateAsync(x => x.SetProperty(c => c.LastSyncedAt, now), ct);
            // Sólo un cobro confirmado con importe contradice la resolución (el mismo criterio que impide resolver, AC-019-15).
            if (status.State == GatewayPaymentState.Approved && status.PaidAmount is > 0
                && !await payments.Discrepancies.AnyAsync(x => x.CheckoutId == checkout.Id && x.Kind == DiscrepancyKinds.ApprovedAfterRelease
                    && x.ProviderPaymentId == status.ProviderPaymentId, ct))
            {
                var discrepancy = new PaymentDiscrepancy
                {
                    Id = Guid.NewGuid(), ClubId = checkout.ClubId, DisciplineId = checkout.DisciplineId, CheckoutId = checkout.Id,
                    Kind = DiscrepancyKinds.ApprovedAfterRelease, ProviderPaymentId = status.ProviderPaymentId, Amount = status.PaidAmount,
                    Detail = $"approved_after_release:{status.Detail}", DetectedAt = now, Status = "Open",
                };
                payments.Discrepancies.Add(discrepancy);
                await payments.UncertainResolutions.Where(x => x.CheckoutId == checkout.Id && x.FlaggedAt == null).ExecuteUpdateAsync(x => x
                    .SetProperty(r => r.FlaggedAt, now).SetProperty(r => r.FlagReason, "approved_after_release"), ct);
                payments.AuditEvents.Add(Audit(checkout, $"system:{gateway.Provider}", "gateway", null, correlationId, "payment.discrepancy.detected", null,
                    new { DiscrepancyId = discrepancy.Id, discrepancy.Kind, status.ProviderPaymentId, status.PaidAmount }));
                await payments.SaveChangesAsync(ct);
                created = true;
            }
            await transaction.CommitAsync(ct);
            payments.ChangeTracker.Clear();
        }
        if (created)
        {
            LogDiscrepancy(logger, checkout.Id, status.ProviderPaymentId);
            await notices.NotifyDisciplineAsync(checkout.ClubId, checkout.DisciplineId, "payment.discrepancy", "Discrepancia en un pago online",
                "El proveedor informó un cobro aprobado para un pago que se había resuelto como impago. No se imputó nada automáticamente: " +
                "el caso queda abierto para revisión.", ct);
        }
    }

    private async Task ApproveAsync(Guid checkoutId, GatewayCheckoutStatus status, string correlationId, CancellationToken ct)
    {
        var connection = billing.Database.GetDbConnection();
        await billing.Database.OpenConnectionAsync(ct);
        try
        {
            await using var transaction = await billing.Database.BeginTransactionAsync(ct);
            payments.Database.SetDbConnection(connection); commercial.Database.SetDbConnection(connection);
            await payments.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);
            await commercial.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);
            await ScopeAsync(billing, tenant.ClubId, tenant.DisciplineId!.Value, ct);
            var checkout = await payments.Checkouts.FromSqlInterpolated($"SELECT * FROM payments.checkouts WHERE \"Id\" = {checkoutId} FOR UPDATE")
                .SingleOrDefaultAsync(ct);
            if (checkout is null || checkout.Status != CheckoutStatuses.Pending) { await transaction.RollbackAsync(ct); return; }
            var items = await payments.CheckoutItems.Where(x => x.CheckoutId == checkoutId).OrderBy(x => x.Period).ThenBy(x => x.FeeId).ToListAsync(ct);
            var actorId = $"system:{gateway.Provider}";
            var now = clock.GetUtcNow();
            var previous = new { checkout.Status };

            var problem = status.PaidAmount != checkout.Total || !string.Equals(status.Currency ?? checkout.Currency, checkout.Currency, StringComparison.Ordinal)
                ? "approved_amount_mismatch" : status.ProviderPaymentId is null ? "approved_without_payment_id" : null;
            FeeSettlementLock? locked = null;
            if (problem is null)
            {
                locked = await new FeeSettlementService(billing).LockPendingAsync(items.Select(x => x.FeeId).ToArray(), checkout.PricedOn, ct);
                if (!locked.Succeeded) problem = "approved_fee_not_pending";
            }
            if (problem is not null)
            {
                // SPEC-019: sin segunda imputación automática; las cuotas siguen protegidas hasta resolver la discrepancia.
                checkout.Status = CheckoutStatuses.Uncertain; checkout.StatusDetail = problem; checkout.ProviderPaymentId = status.ProviderPaymentId;
                checkout.UncertainSince = now;
                checkout.LastSyncedAt = now; checkout.LastSyncError = null; checkout.Version++;
                payments.AuditEvents.Add(Audit(checkout, actorId, "gateway", null, correlationId, "payment.checkout.uncertain", previous,
                    new { checkout.Status, Detail = problem, status.ProviderPaymentId, status.PaidAmount, Expected = checkout.Total }));
                await payments.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                LogUncertain(logger, checkout.Id, problem);
                return;
            }

            var confirmedAt = status.ConfirmedAt ?? now;
            var payment = new Payment
            {
                Id = Guid.NewGuid(), ClubId = checkout.ClubId, DisciplineId = checkout.DisciplineId, Origin = PaymentOrigins.Gateway, Method = checkout.Provider,
                MethodDetail = status.ProviderPaymentId, PaidOn = Today(confirmedAt), Amount = checkout.FeesTotal, Currency = checkout.Currency,
                Status = PaymentStatuses.Confirmed, RegisteredBy = actorId, RegisteredByRole = "gateway", RegisteredAt = now,
                IdempotencyKey = $"checkout:{checkout.Id:N}", RequestHash = checkout.RequestHash,
            };
            var allocations = items.Select(item => new PaymentAllocation
            {
                Id = Guid.NewGuid(), PaymentId = payment.Id, ClubId = checkout.ClubId, DisciplineId = checkout.DisciplineId, FeeId = item.FeeId,
                EnrollmentId = item.EnrollmentId, Period = item.Period, FeeAmount = item.FeeAmount, LateCharge = item.LateCharge, Amount = item.Amount,
                Currency = checkout.Currency,
            }).ToList();
            payments.Payments.Add(payment); payments.Allocations.AddRange(allocations);
            checkout.Status = CheckoutStatuses.Approved; checkout.PaymentId = payment.Id; checkout.ProviderPaymentId = status.ProviderPaymentId;
            checkout.ResolvedAt = now; checkout.LastSyncedAt = now; checkout.LastSyncError = null; checkout.StatusDetail = status.Detail; checkout.Version++;
            foreach (var item in items) item.HoldActive = false;
            // R6.2: el aviso al responsable se despacha desde el outbox, sólo si esta transacción confirma.
            payments.Outbox.Add(new PaymentsOutboxMessage
            {
                Id = Guid.NewGuid(), Type = OutboxTypes.OnlinePaymentApproved, ClubId = checkout.ClubId, DisciplineId = checkout.DisciplineId,
                ResourceId = payment.Id, CreatedAt = now, Status = OutboxStatuses.Pending, NextAttemptAt = now,
            });
            payments.AuditEvents.Add(Audit(checkout, actorId, "gateway", null, correlationId, "payment.checkout.approved", previous,
                new { checkout.Status, PaymentId = payment.Id, status.ProviderPaymentId, checkout.Total, checkout.FeesTotal, checkout.ServiceCharge }));
            await payments.SaveChangesAsync(ct);

            // E3: la cuota se cancela por el importe congelado al crear el checkout, aunque el recargo haya cambiado después.
            var byId = locked!.Fees.ToDictionary(x => x.FeeId);
            var frozen = items.Select(item => byId[item.FeeId] with { FeeAmount = item.FeeAmount, LateCharge = item.LateCharge, TotalDue = item.Amount }).ToList();
            await new FeeSettlementService(billing).SettleAsync(frozen, payment.Id, FeeSettlementOrigins.Gateway, confirmedAt,
                new FeeSettlementActor(actorId, "gateway", null, correlationId), ct);

            // AC-005-06/07/09: cada cuota cuenta una vez para el mínimo comercial, en el mes de confirmación.
            await commercial.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {string.Empty}, true)", ct);
            var counter = new SettlementService(commercial);
            foreach (var item in items)
                await counter.RecordGatewayPaymentAsync(checkout.ClubId, checkout.DisciplineId, item.FeeId, status.ProviderPaymentId!, confirmedAt, ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Otra sincronización concurrente ya imputó este checkout: el estado confirmado decide.
            payments.ChangeTracker.Clear(); billing.ChangeTracker.Clear(); commercial.ChangeTracker.Clear();
        }
        finally
        {
            await commercial.Database.UseTransactionAsync(null, ct);
            await DetachAsync(ct);
        }
    }

    private async Task TransitionAsync(Guid checkoutId, string from, string to, string actorId, string actorType, string? sessionId, string correlationId,
        Action<OnlineCheckout> apply, CancellationToken ct)
    {
        if (!CheckoutStatuses.CanTransition(from, to)) throw new InvalidOperationException($"Invalid checkout transition {from} -> {to}.");
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await ScopeAsync(payments, tenant.ClubId, tenant.DisciplineId!.Value, ct);
        var checkout = await payments.Checkouts.FromSqlInterpolated($"SELECT * FROM payments.checkouts WHERE \"Id\" = {checkoutId} FOR UPDATE").SingleOrDefaultAsync(ct);
        if (checkout is null || checkout.Status != from) { await transaction.RollbackAsync(ct); return; }
        var previous = new { checkout.Status };
        var now = clock.GetUtcNow();
        checkout.Status = to; checkout.LastSyncedAt = now; checkout.Version++;
        apply(checkout);
        if (CheckoutStatuses.Releasing.Contains(to))
        {
            checkout.ResolvedAt = now;
            await payments.CheckoutItems.Where(x => x.CheckoutId == checkoutId && x.HoldActive)
                .ExecuteUpdateAsync(x => x.SetProperty(i => i.HoldActive, false), ct);
        }
        payments.AuditEvents.Add(Audit(checkout, actorId, actorType, sessionId, correlationId, $"payment.checkout.{to.ToLowerInvariant()}", previous,
            new { checkout.Status, checkout.StatusDetail, checkout.ProviderReference, checkout.ProviderPaymentId }));
        await payments.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        payments.ChangeTracker.Clear();
    }

    private async Task RecordSyncErrorAsync(Guid checkoutId, string? error, CancellationToken ct, string? providerPaymentId = null)
    {
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await ScopeAsync(payments, tenant.ClubId, tenant.DisciplineId!.Value, ct);
        var now = clock.GetUtcNow();
        await payments.Checkouts.Where(x => x.Id == checkoutId && x.Status == CheckoutStatuses.Pending).ExecuteUpdateAsync(x => x
            .SetProperty(c => c.LastSyncedAt, now).SetProperty(c => c.LastSyncError, error)
            .SetProperty(c => c.ProviderPaymentId, c => providerPaymentId ?? c.ProviderPaymentId), ct);
        await transaction.CommitAsync(ct);
    }

    public async Task<OnlineCheckout?> LoadAsync(Guid clubId, Guid disciplineId, Guid checkoutId, CancellationToken ct)
    {
        payments.ChangeTracker.Clear();
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await ScopeAsync(payments, clubId, disciplineId, ct);
        var checkout = await payments.Checkouts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == checkoutId, ct);
        await transaction.CommitAsync(ct);
        return checkout;
    }

    /// <summary>Disciplina de un checkout del club: la referencia externa sólo lleva club y checkout.</summary>
    public async Task<Guid?> FindDisciplineAsync(Guid clubId, Guid checkoutId, CancellationToken ct)
    {
        tenant.SetClub(clubId);
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await ScopeAsync(payments, clubId, null, ct);
        var disciplineId = await payments.Checkouts.AsNoTracking().Where(x => x.Id == checkoutId).Select(x => (Guid?)x.DisciplineId).SingleOrDefaultAsync(ct);
        await transaction.CommitAsync(ct);
        return disciplineId;
    }

    public async Task<List<OnlineCheckoutItem>> ItemsAsync(Guid checkoutId, CancellationToken ct)
    {
        var owns = payments.Database.CurrentTransaction is null;
        if (owns) { await payments.Database.BeginTransactionAsync(ct); await ScopeAsync(payments, tenant.ClubId, tenant.DisciplineId, ct); }
        var items = await payments.CheckoutItems.AsNoTracking().Where(x => x.CheckoutId == checkoutId).OrderBy(x => x.Period).ThenBy(x => x.FeeId).ToListAsync(ct);
        if (owns) await payments.Database.CommitTransactionAsync(ct);
        return items;
    }

    private async Task<OnlineCheckout?> LoadReplayAsync(Guid clubId, Guid disciplineId, Guid guardianId, string key, CancellationToken ct)
    {
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await ScopeAsync(payments, clubId, disciplineId, ct);
        var checkout = await payments.Checkouts.AsNoTracking().SingleOrDefaultAsync(x => x.GuardianId == guardianId && x.IdempotencyKey == key, ct);
        await transaction.CommitAsync(ct);
        return checkout;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gateway session creation failed for checkout {CheckoutId}: {Error}")]
    private static partial void LogSessionFailed(ILogger logger, Guid checkoutId, string? error);

    [LoggerMessage(Level = LogLevel.Error, Message = "Released checkout {CheckoutId} reported approved by the gateway ({ProviderPaymentId}): discrepancy opened.")]
    private static partial void LogDiscrepancy(ILogger logger, Guid checkoutId, string? providerPaymentId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Checkout {CheckoutId} marked uncertain: {Problem}")]
    private static partial void LogUncertain(ILogger logger, Guid checkoutId, string problem);

    /// <summary>Desvincula Payments de la transacción compartida ya terminada y cierra la conexión de Billing.</summary>
    private async Task DetachAsync(CancellationToken ct)
    {
        await payments.Database.UseTransactionAsync(null, ct);
        await billing.Database.CloseConnectionAsync();
    }

    private static CheckoutCreationResult Fail(CheckoutCreationFailure failure) => new(failure, null, [], false);

    private static DateOnly Today(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, Zone).DateTime);

    // El canal por defecto no altera el hash, así los checkouts anteriores a QR siguen reconociéndose como el mismo pedido.
    private static string Hash(Guid[] feeIds, string channel) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join(',', feeIds.Select(x => x.ToString("N", CultureInfo.InvariantCulture))) + (channel == CheckoutChannels.Redirect ? string.Empty : "|" + channel))))
        .ToLowerInvariant();

    internal static async Task ScopeAsync(DbContext db, Guid clubId, Guid? disciplineId, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {disciplineId?.ToString() ?? string.Empty}, true)", ct);
    }

    private static PaymentsAuditEvent Audit(OnlineCheckout checkout, string actorId, string actorType, string? sessionId, string correlationId, string action,
        object? previous, object values) => new()
    {
        AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow, ClubId = checkout.ClubId, DisciplineId = checkout.DisciplineId, ActorId = actorId,
        ActorType = actorType, SessionId = sessionId, Action = action, ResourceType = "OnlineCheckout", ResourceId = checkout.Id.ToString(), Result = "succeeded",
        PreviousValues = previous is null ? null : JsonSerializer.Serialize(previous), NewValues = JsonSerializer.Serialize(values),
        CorrelationId = correlationId, SchemaVersion = 1,
    };
}
