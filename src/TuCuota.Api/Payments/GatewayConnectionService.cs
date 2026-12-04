using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TuCuota.Api.Portal;
using TuCuota.Modules.Access.Guardians;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Payments.Gateway;
using TuCuota.Modules.Payments.Persistence;

namespace TuCuota.Api.Payments;

/// <summary>Cifrado de los tokens de la cuenta receptora (E6) con ASP.NET Data Protection. El texto plano sólo vive en memoria.</summary>
public sealed class GatewayTokenProtector(IDataProtectionProvider provider)
{
    private readonly IDataProtector _protector = provider.CreateProtector("TuCuota.Payments.GatewayTokens.v1");
    public string Protect(string token) => _protector.Protect(token);
    public string Unprotect(string protectedToken) => _protector.Unprotect(protectedToken);
}

/// <summary>Parámetros aprobados en E4 (OTP igual a D1) y E6 (renovación 30 días antes del vencimiento).</summary>
public static class GatewayConnectionPolicy
{
    public static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan RenewBefore = TimeSpan.FromDays(30);
}

public enum ConnectionStartFailure { None, Throttled, ProviderUnavailable }
public sealed record ConnectionChallengeResult(ConnectionStartFailure Failure, Guid ChallengeId, int ExpiresInSeconds, int ResendAfterSeconds, string MaskedEmail);
public sealed record ConnectionCompletion(bool Succeeded, string? Error, GatewayConnection? Connection);
/// <summary>Cuenta vigente para cobrar. <c>QrPosExternalId</c> es la caja para QR; sin ella la disciplina sólo cobra por la página de la pasarela.</summary>
public sealed record ActiveConnection(Guid Id, string AccessToken, string? QrPosExternalId = null);
/// <summary>Disponibilidad para iniciar un cobro: la conexión utilizable o el motivo por el que no lo es (SPEC-018).</summary>
public sealed record ConnectionAvailability(ActiveConnection? Connection, string? Reason);
/// <summary>Domicilio real de la sucursal que pide la pasarela para habilitar QR.</summary>
public sealed record QrLocation(string Name, string StreetName, string StreetNumber, string CityName, string StateName, decimal? Latitude, decimal? Longitude);
public enum QrConfigurationFailure { None, NoActiveConnection, GatewayRejected, GatewayUnavailable }

/// <summary>
/// R6.3 — Cuenta receptora por disciplina (SPEC-017; E4–E6). Activar o cambiar la cuenta exige un OTP enviado al correo del administrador
/// de la disciplina y una autorización OAuth en la pasarela; la titularidad se confirma consultando a la pasarela qué cuenta corresponde al
/// token. Una sola cuenta vigente por disciplina; los cambios dejan historia y los pagos ya iniciados conservan su cuenta.
/// </summary>
public sealed partial class GatewayConnectionService(IPaymentGateway gateway, PaymentsDbContext payments, AccessDbContext access, GuardianPortalSecurity security,
    GatewayTokenProtector protector, IEmailDelivery email, TimeProvider clock, ILogger<GatewayConnectionService> logger,
    Reconciliation.IncidentService incidents)
{
    public string Provider => gateway.Provider;

    /// <summary>Emite el OTP de activación al correo del administrador. Reenvío antes de 60 s devuelve el desafío vigente.</summary>
    public async Task<ConnectionChallengeResult> StartAsync(Guid clubId, Guid disciplineId, string administratorId, string administratorEmail,
        string? sessionId, string correlationId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var masked = GuardianPortalSecurity.Mask(administratorEmail);
        // SPEC-018: catálogo deshabilitado o bloqueo global impiden nuevas vinculaciones.
        if (!AllowsLinking(await ProviderSettingAsync(ct))) return new(ConnectionStartFailure.ProviderUnavailable, Guid.Empty, 0, 0, masked);
        string code; GatewayConnectionChallenge challenge;
        await using (var transaction = await payments.Database.BeginTransactionAsync(ct))
        {
            await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
            var recent = await payments.ConnectionChallenges.Where(x => x.AdministratorId == administratorId && x.CreatedAt > now.AddHours(-1))
                .OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
            var latest = recent.FirstOrDefault();
            if (latest is not null && now - latest.CreatedAt < GuardianPortalPolicy.ResendCooldown)
            {
                await transaction.CommitAsync(ct);
                return latest.VerifiedAt is null && latest.ConsumedAt is null
                    ? new(ConnectionStartFailure.None, latest.Id, (int)(latest.ExpiresAt - now).TotalSeconds,
                        (int)Math.Ceiling((GuardianPortalPolicy.ResendCooldown - (now - latest.CreatedAt)).TotalSeconds), masked)
                    : new(ConnectionStartFailure.Throttled, Guid.Empty, 0, (int)Math.Ceiling((GuardianPortalPolicy.ResendCooldown - (now - latest.CreatedAt)).TotalSeconds), masked);
            }
            if (recent.Count >= GuardianPortalPolicy.MaxRequestsPerHour)
            {
                payments.AuditEvents.Add(Audit(clubId, disciplineId, administratorId, sessionId, correlationId, "payment.connection.otp_throttled",
                    "GatewayConnectionChallenge", administratorId, null, new { recent.Count }, "rejected"));
                await payments.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return new(ConnectionStartFailure.Throttled, Guid.Empty, 0, 3600, masked);
            }
            foreach (var open in recent.Where(x => x.ConsumedAt is null && x.ExpiresAt > now)) { open.ConsumedAt = now; open.Result = "superseded"; }
            code = GuardianPortalSecurity.NewCode();
            var id = Guid.NewGuid();
            challenge = new GatewayConnectionChallenge
            {
                Id = id, ClubId = clubId, DisciplineId = disciplineId, AdministratorId = administratorId, Provider = gateway.Provider,
                CodeHash = security.Hash("gateway-connection-otp", id.ToString("N"), code), CreatedAt = now, ExpiresAt = now + GuardianPortalPolicy.CodeLifetime,
            };
            payments.ConnectionChallenges.Add(challenge);
            payments.AuditEvents.Add(Audit(clubId, disciplineId, administratorId, sessionId, correlationId, "payment.connection.otp_requested",
                "GatewayConnectionChallenge", id.ToString(), null, new { MaskedEmail = masked, email.Channel }));
            await payments.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        // ADR-0010: el correo sale después del commit.
        var clubName = await ClubNameAsync(clubId, ct);
        await email.DeliverAsync(new OutboundEmail(now, clubId, "payment.connection.code", administratorEmail, clubName,
            $"Código para vincular la cuenta de cobro de {clubName}",
            $"Tu código para vincular o cambiar la cuenta que recibe los pagos online es {code}. Vence en {(int)GuardianPortalPolicy.CodeLifetime.TotalMinutes} minutos. " +
            "Si no lo pediste, no lo compartas y avisá al club.", code), ct);
        return new(ConnectionStartFailure.None, challenge.Id, (int)GuardianPortalPolicy.CodeLifetime.TotalSeconds, (int)GuardianPortalPolicy.ResendCooldown.TotalSeconds, masked);
    }

    /// <summary>Valida el OTP y devuelve la URL de autorización OAuth con un estado de un solo uso, ligado al administrador.</summary>
    public async Task<string?> VerifyAsync(Guid clubId, Guid disciplineId, string administratorId, Guid challengeId, string code, string redirectUri,
        string? sessionId, string correlationId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
        var challenge = await payments.ConnectionChallenges.SingleOrDefaultAsync(x => x.Id == challengeId && x.AdministratorId == administratorId, ct);
        if (challenge is null || challenge.ConsumedAt is not null || challenge.VerifiedAt is not null || challenge.ExpiresAt <= now
            || challenge.Attempts >= GuardianPortalPolicy.MaxFailedAttempts)
        {
            await transaction.RollbackAsync(ct);
            return null;
        }
        if (code.Length != GuardianPortalPolicy.CodeDigits || !CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.ASCII.GetBytes(security.Hash("gateway-connection-otp", challenge.Id.ToString("N"), code)),
                System.Text.Encoding.ASCII.GetBytes(challenge.CodeHash)))
        {
            challenge.Attempts++;
            if (challenge.Attempts >= GuardianPortalPolicy.MaxFailedAttempts) { challenge.ConsumedAt = now; challenge.Result = "locked"; }
            payments.AuditEvents.Add(Audit(clubId, disciplineId, administratorId, sessionId, correlationId,
                challenge.ConsumedAt is null ? "payment.connection.otp_failed" : "payment.connection.otp_locked", "GatewayConnectionChallenge",
                challenge.Id.ToString(), null, new { challenge.Attempts }, "rejected"));
            await payments.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return null;
        }
        var state = Base64Url(RandomNumberGenerator.GetBytes(32));
        challenge.VerifiedAt = now; challenge.StateHash = StateHash(state); challenge.StateExpiresAt = now + GatewayConnectionPolicy.StateLifetime;
        payments.AuditEvents.Add(Audit(clubId, disciplineId, administratorId, sessionId, correlationId, "payment.connection.otp_verified",
            "GatewayConnectionChallenge", challenge.Id.ToString(), null, new { challenge.StateExpiresAt }));
        await payments.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return gateway.BuildAuthorizationUrl(state, redirectUri);
    }

    /// <summary>
    /// Retorno de OAuth. Consume el estado (un solo uso, mismo administrador), canjea el código, verifica la titularidad (E5), cifra los
    /// tokens (E6) y activa la nueva cuenta; la anterior queda reemplazada. Nada cambia si cualquier paso falla.
    /// </summary>
    public async Task<ConnectionCompletion> CompleteAsync(Guid clubId, Guid disciplineId, string administratorId, string administratorEmail, string? state,
        string? code, string? error, string redirectUri, string? sessionId, string correlationId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(state) || state.Length > 100) return new(false, "invalid_state", null);
        var now = clock.GetUtcNow();
        GatewayConnectionChallenge? challenge;
        await using (var transaction = await payments.Database.BeginTransactionAsync(ct))
        {
            await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
            var hash = StateHash(state);
            challenge = await payments.ConnectionChallenges.SingleOrDefaultAsync(x => x.StateHash == hash, ct);
            if (challenge is null || challenge.AdministratorId != administratorId || challenge.ConsumedAt is not null || challenge.StateExpiresAt <= now)
            {
                await transaction.RollbackAsync(ct);
                return new(false, "invalid_state", null);
            }
            // El estado se consume antes de llamar a la pasarela: un retorno repetido o robado no sirve dos veces.
            challenge.ConsumedAt = now; challenge.Result = "callback_received";
            await payments.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }

        string? failure = null; GatewaySellerCredentials? credentials = null; GatewaySellerAccount? account = null;
        if (!AllowsLinking(await ProviderSettingAsync(ct))) failure = "provider_unavailable";
        else if (!string.IsNullOrEmpty(error) || string.IsNullOrWhiteSpace(code)) failure = error == "access_denied" ? "authorization_denied" : "authorization_failed";
        else
        {
            try
            {
                credentials = await gateway.ExchangeAuthorizationCodeAsync(code, redirectUri, ct);
                account = await gateway.GetSellerAccountAsync(credentials.AccessToken, ct);
                // E5: la cuenta del token debe ser la misma que informó el canje.
                if (!string.Equals(account.SellerAccountId, credentials.SellerAccountId, StringComparison.Ordinal)) failure = "seller_mismatch";
            }
            catch (GatewayAuthorizationException) { failure = "authorization_failed"; }
            catch (Exception exception) when (exception is GatewayUnavailableException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                failure = "gateway_unavailable";
            }
        }
        if (failure is not null)
        {
            await RecordChallengeResultAsync(clubId, disciplineId, challenge.Id, failure, administratorId, sessionId, correlationId, ct);
            return new(false, failure, null);
        }

        GatewayConnection created; GatewayConnection? previous = null;
        try
        {
            await using var transaction = await payments.Database.BeginTransactionAsync(ct);
            await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
            previous = await payments.Connections.FromSqlInterpolated(
                    $"SELECT * FROM payments.connections WHERE \"DisciplineId\" = {disciplineId} AND \"Status\" = 'Active' FOR UPDATE").SingleOrDefaultAsync(ct);
            if (previous is not null)
            {
                previous.Status = ConnectionStatuses.Replaced; previous.EndedAt = now; previous.EndedBy = administratorId; previous.EndReason = "replaced"; previous.Version++;
                await payments.SaveChangesAsync(ct);
            }
            created = new GatewayConnection
            {
                Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, Provider = gateway.Provider, Status = ConnectionStatuses.Active,
                SellerAccountId = account!.SellerAccountId, SellerLabel = MaskLabel(account.Label), EncryptedAccessToken = protector.Protect(credentials!.AccessToken),
                EncryptedRefreshToken = credentials.RefreshToken is null ? null : protector.Protect(credentials.RefreshToken), TokenExpiresAt = credentials.ExpiresAt,
                ActivatedAt = now, ActivatedBy = administratorId,
            };
            payments.Connections.Add(created);
            var stored = await payments.ConnectionChallenges.SingleAsync(x => x.Id == challenge.Id, ct);
            stored.Result = "activated";
            payments.AuditEvents.Add(Audit(clubId, disciplineId, administratorId, sessionId, correlationId,
                previous is null ? "payment.connection.activated" : "payment.connection.replaced", "GatewayConnection", created.Id.ToString(),
                previous is null ? null : new { ConnectionId = previous.Id, previous.SellerAccountId, previous.SellerLabel },
                new { created.Provider, created.SellerAccountId, created.SellerLabel, created.TokenExpiresAt }));
            await payments.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Otra activación concurrente ganó: ésta no cambia nada.
            payments.ChangeTracker.Clear();
            await RecordChallengeResultAsync(clubId, disciplineId, challenge.Id, "concurrent_activation", administratorId, sessionId, correlationId, ct);
            return new(false, "concurrent_activation", null);
        }
        await SecurityNoticeAsync(clubId, administratorEmail, previous is null
            ? $"Se vinculó la cuenta {created.SellerLabel} para recibir los pagos online de la disciplina."
            : $"Se cambió la cuenta que recibe los pagos online de la disciplina: antes {previous.SellerLabel}, ahora {created.SellerLabel}.", ct);
        return new(true, null, created);
    }

    /// <summary>Desvinculación por el administrador: deja de iniciar cobros; los pagos ya iniciados siguen consultándose.</summary>
    public async Task<GatewayConnection?> RevokeAsync(Guid clubId, Guid disciplineId, string administratorId, string administratorEmail, string reason,
        string? sessionId, string correlationId, CancellationToken ct)
    {
        var ended = await EndActiveAsync(clubId, disciplineId, null, ConnectionStatuses.Revoked, administratorId, reason, sessionId, correlationId, ct);
        if (ended is not null)
            await SecurityNoticeAsync(clubId, administratorEmail, $"Se desvinculó la cuenta {ended.SellerLabel}: la disciplina no puede recibir pagos online hasta vincular otra.", ct);
        return ended;
    }

    /// <summary>
    /// Pago con QR (aprobado por Tomi el 2026-12-04): da de alta una sucursal y una caja en la cuenta receptora vigente. Los identificadores
    /// externos salen del id de la conexión, así repetir el alta no duplica nada en la pasarela. Una cuenta nueva necesita su propio alta.
    /// </summary>
    public async Task<(QrConfigurationFailure Failure, GatewayConnection? Connection)> ConfigureQrAsync(Guid clubId, Guid disciplineId, string administratorId,
        QrLocation location, string? sessionId, string correlationId, CancellationToken ct)
    {
        var connection = await LoadAsync(clubId, disciplineId, x => x.Status == ConnectionStatuses.Active && x.Provider == gateway.Provider, ct);
        if (connection is null) return (QrConfigurationFailure.NoActiveConnection, null);
        var suffix = connection.Id.ToString("N");
        GatewayQrPointOfSale pos;
        try
        {
            pos = await gateway.CreateQrPointOfSaleAsync(new GatewayQrPointOfSaleRequest(protector.Unprotect(connection.EncryptedAccessToken),
                connection.SellerAccountId, location.Name, "TCS" + suffix, "TCP" + suffix, location.StreetName, location.StreetNumber, location.CityName,
                location.StateName, location.Latitude, location.Longitude, $"qr-pos-{suffix}"), ct);
        }
        catch (GatewayAuthorizationException exception)
        {
            LogQrFailed(logger, connection.Id, exception.Message);
            return (QrConfigurationFailure.GatewayRejected, null);
        }
        catch (Exception exception) when (exception is GatewayUnavailableException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            LogQrFailed(logger, connection.Id, exception.Message);
            return (QrConfigurationFailure.GatewayUnavailable, null);
        }
        var address = $"{location.StreetName} {location.StreetNumber}, {location.CityName}, {location.StateName}";
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
        var stored = await payments.Connections.FromSqlInterpolated(
            $"SELECT * FROM payments.connections WHERE \"Id\" = {connection.Id} AND \"Status\" = 'Active' FOR UPDATE").SingleOrDefaultAsync(ct);
        if (stored is null) { await transaction.RollbackAsync(ct); return (QrConfigurationFailure.NoActiveConnection, null); }
        var previous = stored.QrPosExternalId is null ? null : new { stored.QrStoreId, stored.QrPosExternalId, stored.QrAddress };
        stored.QrStoreId = pos.StoreId; stored.QrPosExternalId = pos.PosExternalId; stored.QrAddress = address;
        stored.QrConfiguredAt = clock.GetUtcNow(); stored.QrConfiguredBy = administratorId; stored.Version++;
        payments.AuditEvents.Add(Audit(clubId, disciplineId, administratorId, sessionId, correlationId, "payment.connection.qr_configured", "GatewayConnection",
            stored.Id.ToString(), previous, new { stored.QrStoreId, stored.QrPosExternalId, stored.QrAddress }));
        await payments.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return (QrConfigurationFailure.None, stored);
    }

    /// <summary>Cuenta vigente para iniciar un cobro, con el token descifrado. <c>null</c> si la disciplina no tiene cuenta operativa.</summary>
    public async Task<ActiveConnection?> GetActiveAsync(Guid clubId, Guid disciplineId, CancellationToken ct) =>
        (await AvailabilityAsync(clubId, disciplineId, ct)).Connection;

    /// <summary>
    /// SPEC-018: sólo cobra una cuenta vigente, operativa y de un proveedor sin bloqueo operativo global. Una recuperación de la cuenta
    /// nunca levanta el bloqueo global.
    /// </summary>
    public async Task<ConnectionAvailability> AvailabilityAsync(Guid clubId, Guid disciplineId, CancellationToken ct)
    {
        var connection = await LoadAsync(clubId, disciplineId, x => x.Status == ConnectionStatuses.Active && x.Provider == gateway.Provider, ct);
        if (connection is null || connection.TokenExpiresAt <= clock.GetUtcNow()) return new(null, "gateway_connection_unavailable");
        var setting = await ProviderSettingAsync(ct);
        if (setting.GlobalBlock == ProviderBlocks.Operational) return new(null, "gateway_provider_blocked");
        if (setting.RevalidateSince is { } since && (connection.LastCheckedAt is null || connection.LastCheckedAt < since))
            return new(null, "gateway_connection_validating");
        if (connection.Health != ConnectionHealth.Operational) return new(null, "gateway_connection_suspended");
        return new(new ActiveConnection(connection.Id, protector.Unprotect(connection.EncryptedAccessToken), connection.QrPosExternalId), null);
    }

    /// <summary>Configuración vigente del proveedor (versión más reciente) o los valores aprobados en E7.</summary>
    public async Task<GatewayProviderSetting> ProviderSettingAsync(CancellationToken ct) =>
        await payments.ProviderSettings.AsNoTracking().Where(x => x.Provider == gateway.Provider).OrderByDescending(x => x.SetAt).FirstOrDefaultAsync(ct)
        ?? GatewayProviderSetting.Default(gateway.Provider);

    /// <summary>Versiones de la configuración del proveedor, de la más reciente a la más antigua (SPEC-018: valor anterior, nuevo, fecha y responsable).</summary>
    public Task<List<GatewayProviderSetting>> ProviderSettingHistoryAsync(CancellationToken ct) =>
        payments.ProviderSettings.AsNoTracking().Where(x => x.Provider == gateway.Provider).OrderByDescending(x => x.SetAt).ToListAsync(ct);

    /// <summary>
    /// Superadministrador: catálogo, bloqueo global y parámetros de monitoreo. Cada cambio es una versión nueva (append-only). Levantar un bloqueo
    /// operativo obliga a validar cada conexión antes de volver a cobrar; nunca genera cobros (AC-018-15–17).
    /// </summary>
    public async Task<GatewayProviderSetting> SetProviderSettingAsync(bool catalogEnabled, string globalBlock, int monitorIntervalMinutes, int failureThreshold,
        int? uncertainAlertHours, string reason, string actorId, CancellationToken ct)
    {
        var previous = await ProviderSettingAsync(ct);
        var now = clock.GetUtcNow();
        if (now <= previous.SetAt) now = previous.SetAt.AddTicks(10);
        var setting = new GatewayProviderSetting
        {
            Id = Guid.NewGuid(), Provider = gateway.Provider, CatalogEnabled = catalogEnabled, GlobalBlock = globalBlock,
            MonitorIntervalMinutes = monitorIntervalMinutes, FailureThreshold = failureThreshold,
            UncertainAlertHours = uncertainAlertHours ?? previous.UncertainAlertHours,
            RevalidateSince = globalBlock == ProviderBlocks.Operational ? null
                : previous.GlobalBlock == ProviderBlocks.Operational ? now : previous.RevalidateSince,
            Reason = reason, SetBy = actorId, SetAt = now,
        };
        payments.ProviderSettings.Add(setting);
        await payments.SaveChangesAsync(ct);
        payments.ChangeTracker.Clear();
        LogProviderSettingChanged(logger, gateway.Provider, globalBlock, catalogEnabled, actorId);
        return setting;
    }

    private static bool AllowsLinking(GatewayProviderSetting setting) => setting.CatalogEnabled && setting.GlobalBlock == ProviderBlocks.None;

    /// <summary>
    /// R6.5 (E7) — Verifica sin cobrar las cuentas vigentes del club que superaron el intervalo, o que no se verificaron desde el último cambio
    /// global (reactivación). Autorización revocada bloquea la conexión; configuración inválida la bloquea; fallas temporales consecutivas la
    /// suspenden; la primera verificación exitosa la reactiva.
    /// </summary>
    public async Task<int> MonitorAsync(Guid clubId, CancellationToken ct)
    {
        var setting = await ProviderSettingAsync(ct);
        var now = clock.GetUtcNow();
        var threshold = now.AddMinutes(-setting.MonitorIntervalMinutes);
        var since = setting.SetAt;
        List<GatewayConnection> due;
        await using (var transaction = await payments.Database.BeginTransactionAsync(ct))
        {
            await OnlineCheckoutService.ScopeAsync(payments, clubId, null, ct);
            due = await payments.Connections.AsNoTracking().Where(x => x.Provider == gateway.Provider && x.Status == ConnectionStatuses.Active
                && (x.LastCheckedAt == null || x.LastCheckedAt <= threshold || x.LastCheckedAt < since)).ToListAsync(ct);
            await transaction.CommitAsync(ct);
        }
        foreach (var connection in due)
        {
            var correlationId = $"monitor:{connection.Id:N}";
            try
            {
                var check = await gateway.CheckSellerAsync(protector.Unprotect(connection.EncryptedAccessToken), ct);
                await RecordHealthAsync(connection, check.CanCollect ? null : check.Reason ?? "seller_cannot_collect", temporary: false, setting, correlationId, ct);
            }
            catch (GatewayAuthorizationException)
            {
                await BlockAsync(connection.ClubId, connection.DisciplineId, connection.Id, "provider_authorization_rejected", correlationId, ct);
            }
            catch (Exception exception) when (exception is GatewayUnavailableException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                await RecordHealthAsync(connection, exception is GatewayUnavailableException ? exception.Message : exception.GetType().Name, temporary: true,
                    setting, correlationId, ct);
            }
        }
        return due.Count;
    }

    /// <summary>Error real al cobrar (SPEC-018): cuenta como falla temporal de la conexión, igual que una verificación fallida.</summary>
    public async Task RecordTemporaryFailureAsync(Guid clubId, Guid disciplineId, Guid connectionId, string error, string correlationId, CancellationToken ct)
    {
        var connection = await LoadAsync(clubId, disciplineId, x => x.Id == connectionId && x.Status == ConnectionStatuses.Active, ct);
        if (connection is not null) await RecordHealthAsync(connection, error, temporary: true, await ProviderSettingAsync(ct), correlationId, ct);
    }

    private async Task RecordHealthAsync(GatewayConnection snapshot, string? problem, bool temporary, GatewayProviderSetting setting, string correlationId,
        CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        string? previousHealth, newHealth;
        await using (var transaction = await payments.Database.BeginTransactionAsync(ct))
        {
            await OnlineCheckoutService.ScopeAsync(payments, snapshot.ClubId, snapshot.DisciplineId, ct);
            var connection = await payments.Connections.FromSqlInterpolated(
                $"SELECT * FROM payments.connections WHERE \"Id\" = {snapshot.Id} FOR UPDATE").SingleOrDefaultAsync(ct);
            if (connection is null || connection.Status != ConnectionStatuses.Active) { await transaction.RollbackAsync(ct); return; }
            previousHealth = connection.Health;
            connection.LastCheckedAt = now; connection.LastCheckError = problem is null ? null : problem[..Math.Min(problem.Length, 200)];
            if (problem is null) { connection.ConsecutiveFailures = 0; connection.Health = ConnectionHealth.Operational; }
            else if (!temporary) connection.Health = ConnectionHealth.Blocked;
            else
            {
                connection.ConsecutiveFailures++;
                // Un error aislado nunca desconecta: sólo el umbral consecutivo suspende (E7).
                if (connection.Health == ConnectionHealth.Operational && connection.ConsecutiveFailures >= setting.FailureThreshold)
                    connection.Health = ConnectionHealth.Suspended;
            }
            newHealth = connection.Health;
            if (newHealth != previousHealth)
            {
                connection.HealthChangedAt = now;
                payments.AuditEvents.Add(Audit(connection.ClubId, connection.DisciplineId, $"system:{gateway.Provider}", null, correlationId,
                    $"payment.connection.{newHealth.ToLowerInvariant()}", "GatewayConnection", connection.Id.ToString(), new { Health = previousHealth },
                    new { Health = newHealth, connection.ConsecutiveFailures, Detail = connection.LastCheckError }));
            }
            connection.Version++;
            await payments.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            payments.ChangeTracker.Clear();
        }
        if (newHealth == previousHealth) return;
        // Un aviso por transición: las verificaciones siguientes en el mismo estado no repiten avisos (SPEC-018).
        var text = newHealth switch
        {
            ConnectionHealth.Operational => $"La cuenta {snapshot.SellerLabel} volvió a funcionar. La disciplina ya puede recibir pagos online.",
            ConnectionHealth.Suspended => $"La pasarela de pagos no respondió en las últimas verificaciones de la cuenta {snapshot.SellerLabel}. Los pagos online de la disciplina quedan suspendidos hasta que vuelva a responder; los pagos en curso no se pierden.",
            _ => $"La cuenta {snapshot.SellerLabel} no puede cobrar ({problem}). Los pagos online de la disciplina quedan bloqueados hasta que se resuelva en la cuenta.",
        };
        await NotifyDisciplineAdministratorsAsync(snapshot.ClubId, snapshot.DisciplineId, text, ct);
        // R6.7 (E13): la indisponibilidad es un incidente interno por disciplina y proveedor; lo resuelve la recuperación verificada.
        if (newHealth == ConnectionHealth.Operational)
            await incidents.ResolveAsync(snapshot.ClubId, snapshot.DisciplineId, snapshot.Provider, TuCuota.Modules.Notifications.Domain.IncidentTypes.ConnectionUnavailable,
                TuCuota.Modules.Notifications.Domain.IncidentResolutionSources.Automatic, null, "connection_verified", ct);
        else
            await incidents.RaiseAsync(snapshot.ClubId, snapshot.DisciplineId, snapshot.Provider, TuCuota.Modules.Notifications.Domain.IncidentTypes.ConnectionUnavailable,
                newHealth == ConnectionHealth.Suspended ? "Pagos online suspendidos" : "Pagos online bloqueados", text, ct);
    }

    /// <summary>Token de la cuenta con la que se creó un checkout, aunque después haya sido reemplazada (SPEC-017).</summary>
    public async Task<string?> GetTokenAsync(Guid clubId, Guid disciplineId, Guid connectionId, CancellationToken ct)
    {
        var connection = await LoadAsync(clubId, disciplineId, x => x.Id == connectionId, ct);
        return connection is null ? null : protector.Unprotect(connection.EncryptedAccessToken);
    }

    /// <summary>La pasarela rechazó el token vigente: la conexión deja de estar operativa (E6) y se avisa al administrador.</summary>
    public async Task BlockAsync(Guid clubId, Guid disciplineId, Guid connectionId, string reason, string correlationId, CancellationToken ct)
    {
        var ended = await EndActiveAsync(clubId, disciplineId, connectionId, ConnectionStatuses.Revoked, $"system:{gateway.Provider}", reason, null, correlationId, ct);
        if (ended is not null) await NotifyDisciplineAdministratorsAsync(clubId, disciplineId,
            $"La cuenta {ended.SellerLabel} dejó de autorizar a TuCuota. Los pagos online de la disciplina quedan suspendidos hasta volver a vincular una cuenta.", ct);
    }

    /// <summary>E6 — Renueva los tokens que vencen dentro de 30 días; vence o bloquea las conexiones que ya no pueden renovarse.</summary>
    public async Task<int> RenewDueAsync(Guid clubId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        List<GatewayConnection> due;
        await using (var transaction = await payments.Database.BeginTransactionAsync(ct))
        {
            await OnlineCheckoutService.ScopeAsync(payments, clubId, null, ct);
            due = await payments.Connections.AsNoTracking().Where(x => x.Provider == gateway.Provider && x.Status == ConnectionStatuses.Active
                && x.TokenExpiresAt <= now + GatewayConnectionPolicy.RenewBefore).ToListAsync(ct);
            await transaction.CommitAsync(ct);
        }
        var renewed = 0;
        foreach (var connection in due)
        {
            var correlationId = $"renew:{connection.Id:N}";
            if (connection.EncryptedRefreshToken is null)
            {
                if (connection.TokenExpiresAt <= now) await ExpireAsync(connection, correlationId, ct);
                continue;
            }
            GatewaySellerCredentials credentials;
            try { credentials = await gateway.RefreshCredentialsAsync(protector.Unprotect(connection.EncryptedRefreshToken), ct); }
            catch (GatewayAuthorizationException)
            {
                await BlockAsync(connection.ClubId, connection.DisciplineId, connection.Id, "provider_authorization_revoked", correlationId, ct);
                continue;
            }
            catch (Exception exception) when (exception is GatewayUnavailableException or HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                LogRenewalDeferred(logger, connection.Id, exception.GetType().Name);
                if (connection.TokenExpiresAt <= now) await ExpireAsync(connection, correlationId, ct);
                continue;
            }
            if (!string.Equals(credentials.SellerAccountId, connection.SellerAccountId, StringComparison.Ordinal))
            {
                await BlockAsync(connection.ClubId, connection.DisciplineId, connection.Id, "seller_mismatch", correlationId, ct);
                continue;
            }
            await using var transaction = await payments.Database.BeginTransactionAsync(ct);
            await OnlineCheckoutService.ScopeAsync(payments, connection.ClubId, connection.DisciplineId, ct);
            var stored = await payments.Connections.FromSqlInterpolated(
                $"SELECT * FROM payments.connections WHERE \"Id\" = {connection.Id} FOR UPDATE").SingleAsync(ct);
            if (stored.Status != ConnectionStatuses.Active) { await transaction.RollbackAsync(ct); continue; }
            stored.EncryptedAccessToken = protector.Protect(credentials.AccessToken);
            stored.EncryptedRefreshToken = credentials.RefreshToken is null ? stored.EncryptedRefreshToken : protector.Protect(credentials.RefreshToken);
            stored.TokenExpiresAt = credentials.ExpiresAt; stored.LastRefreshedAt = now; stored.Version++;
            payments.AuditEvents.Add(Audit(stored.ClubId, stored.DisciplineId, $"system:{gateway.Provider}", null, correlationId, "payment.connection.renewed",
                "GatewayConnection", stored.Id.ToString(), new { TokenExpiresAt = connection.TokenExpiresAt }, new { stored.TokenExpiresAt }));
            await payments.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            payments.ChangeTracker.Clear();
            renewed++;
        }
        return renewed;
    }

    public async Task<List<GatewayConnection>> HistoryAsync(Guid clubId, Guid disciplineId, CancellationToken ct)
    {
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
        var list = await payments.Connections.AsNoTracking().OrderByDescending(x => x.ActivatedAt).Take(20).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return list;
    }

    private async Task ExpireAsync(GatewayConnection connection, string correlationId, CancellationToken ct)
    {
        var ended = await EndActiveAsync(connection.ClubId, connection.DisciplineId, connection.Id, ConnectionStatuses.Expired, $"system:{gateway.Provider}",
            "token_expired", null, correlationId, ct);
        if (ended is not null) await NotifyDisciplineAdministratorsAsync(connection.ClubId, connection.DisciplineId,
            $"Venció la autorización de la cuenta {ended.SellerLabel}. Los pagos online de la disciplina quedan suspendidos hasta volver a vincular una cuenta.", ct);
    }

    private async Task<GatewayConnection?> EndActiveAsync(Guid clubId, Guid disciplineId, Guid? connectionId, string status, string actorId, string reason,
        string? sessionId, string correlationId, CancellationToken ct)
    {
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
        var connection = await payments.Connections.FromSqlInterpolated(
            $"SELECT * FROM payments.connections WHERE \"DisciplineId\" = {disciplineId} AND \"Status\" = 'Active' FOR UPDATE").SingleOrDefaultAsync(ct);
        if (connection is null || (connectionId is not null && connection.Id != connectionId)) { await transaction.RollbackAsync(ct); return null; }
        var now = clock.GetUtcNow();
        connection.Status = status; connection.EndedAt = now; connection.EndedBy = actorId; connection.EndReason = reason; connection.Version++;
        payments.AuditEvents.Add(Audit(clubId, disciplineId, actorId, sessionId, correlationId, $"payment.connection.{status.ToLowerInvariant()}", "GatewayConnection",
            connection.Id.ToString(), new { Status = ConnectionStatuses.Active }, new { connection.Status, connection.EndReason }));
        await payments.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        payments.ChangeTracker.Clear();
        return connection;
    }

    private async Task<GatewayConnection?> LoadAsync(Guid clubId, Guid disciplineId, System.Linq.Expressions.Expression<Func<GatewayConnection, bool>> filter,
        CancellationToken ct)
    {
        var owns = payments.Database.CurrentTransaction is null;
        if (owns) { await payments.Database.BeginTransactionAsync(ct); await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct); }
        var connection = await payments.Connections.AsNoTracking().Where(x => x.DisciplineId == disciplineId).Where(filter).SingleOrDefaultAsync(ct);
        if (owns) await payments.Database.CommitTransactionAsync(ct);
        return connection;
    }

    private async Task RecordChallengeResultAsync(Guid clubId, Guid disciplineId, Guid challengeId, string result, string administratorId, string? sessionId,
        string correlationId, CancellationToken ct)
    {
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
        var challenge = await payments.ConnectionChallenges.SingleAsync(x => x.Id == challengeId, ct);
        challenge.Result = result;
        payments.AuditEvents.Add(Audit(clubId, disciplineId, administratorId, sessionId, correlationId, "payment.connection.failed", "GatewayConnectionChallenge",
            challengeId.ToString(), null, new { Detail = result }, "rejected"));
        await payments.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        payments.ChangeTracker.Clear();
        LogLinkFailed(logger, challengeId, result);
    }

    /// <summary>Aviso de seguridad (SPEC-017): al administrador que operó y a los superadministradores.</summary>
    private async Task SecurityNoticeAsync(Guid clubId, string administratorEmail, string text, CancellationToken ct)
    {
        var recipients = new List<string> { administratorEmail };
        recipients.AddRange(await access.PlatformAdministrators.AsNoTracking().Where(x => x.IsActive).Select(x => x.Email).ToListAsync(ct));
        await SendAsync(clubId, recipients, text, ct);
    }

    private async Task NotifyDisciplineAdministratorsAsync(Guid clubId, Guid disciplineId, string text, CancellationToken ct)
    {
        var recipients = await InAccessScopeAsync(clubId, () => access.AdministrativeAccounts.AsNoTracking()
            .Where(x => x.ClubId == clubId && x.DisciplineId == disciplineId && x.Role == "DisciplineAdministrator").Select(x => x.Email).ToListAsync(ct), ct);
        recipients.AddRange(await access.PlatformAdministrators.AsNoTracking().Where(x => x.IsActive).Select(x => x.Email).ToListAsync(ct));
        await SendAsync(clubId, recipients, text, ct);
    }

    private async Task SendAsync(Guid clubId, IEnumerable<string> recipients, string text, CancellationToken ct)
    {
        var clubName = await ClubNameAsync(clubId, ct);
        foreach (var to in recipients.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                await email.DeliverAsync(new OutboundEmail(clock.GetUtcNow(), clubId, "payment.connection.security", to, clubName,
                    $"Aviso de seguridad: cuenta de cobro de {clubName}", text), ct);
            }
#pragma warning disable CA1031 // Un aviso fallido no deshace el cambio ya confirmado; queda en el log.
            catch (Exception exception) when (!ct.IsCancellationRequested)
#pragma warning restore CA1031
            {
                LogNoticeFailed(logger, exception);
            }
        }
    }

    private Task<string> ClubNameAsync(Guid clubId, CancellationToken ct) =>
        InAccessScopeAsync(clubId, () => access.Clubs.AsNoTracking().IgnoreQueryFilters().Where(x => x.Id == clubId).Select(x => x.Name).SingleAsync(ct), ct);

    /// <summary>Lee Access con el club fijado; reutiliza la transacción de la solicitud si ya existe.</summary>
    private async Task<T> InAccessScopeAsync<T>(Guid clubId, Func<Task<T>> read, CancellationToken ct)
    {
        var owns = access.Database.CurrentTransaction is null;
        if (owns) await access.Database.BeginTransactionAsync(ct);
        try
        {
            await access.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
            return await read();
        }
        finally
        {
            if (owns) await access.Database.CommitTransactionAsync(ct);
        }
    }

    /// <summary>Muestra la cuenta sin exponerla completa: correo enmascarado o los primeros caracteres del alias.</summary>
    internal static string MaskLabel(string label)
    {
        label = label.Trim();
        if (label.Contains('@', StringComparison.Ordinal)) return GuardianPortalSecurity.Mask(label);
        return label.Length <= 40 ? label : label[..40];
    }

    private string StateHash(string state) => security.Hash("gateway-connection-state", state);

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private PaymentsAuditEvent Audit(Guid clubId, Guid disciplineId, string actorId, string? sessionId, string correlationId, string action, string resourceType,
        string resourceId, object? previous, object values, string result = "succeeded") => new()
    {
        AuditId = Guid.NewGuid(), OccurredAt = clock.GetUtcNow(), ClubId = clubId, DisciplineId = disciplineId, ActorId = actorId,
        ActorType = actorId.StartsWith("system:", StringComparison.Ordinal) ? "gateway" : "administrator", SessionId = sessionId, Action = action,
        ResourceType = resourceType, ResourceId = resourceId, Result = result, PreviousValues = previous is null ? null : JsonSerializer.Serialize(previous),
        NewValues = JsonSerializer.Serialize(values), CorrelationId = correlationId, SchemaVersion = 1,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "QR point of sale for connection {ConnectionId} failed: {Error}")]
    private static partial void LogQrFailed(ILogger logger, Guid connectionId, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gateway connection link {ChallengeId} failed: {Result}")]
    private static partial void LogLinkFailed(ILogger logger, Guid challengeId, string result);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gateway token renewal for connection {ConnectionId} deferred: {Error}")]
    private static partial void LogRenewalDeferred(ILogger logger, Guid connectionId, string error);

    [LoggerMessage(Level = LogLevel.Information, Message = "Gateway provider {Provider} setting changed: block {GlobalBlock}, catalog {CatalogEnabled}, by {Actor}")]
    private static partial void LogProviderSettingChanged(ILogger logger, string provider, string globalBlock, bool catalogEnabled, string actor);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Gateway connection security notice failed.")]
    private static partial void LogNoticeFailed(ILogger logger, Exception exception);
}
