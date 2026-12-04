using System.Data;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using TuCuota.Api.Authentication;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Auditing;
using TuCuota.Modules.Access.Guardians;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Billing.Services;
using TuCuota.Modules.Notifications.Domain;
using TuCuota.Modules.Notifications.Persistence;
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Payments.Gateway;
using TuCuota.Modules.Payments.Persistence;
using TuCuota.Modules.Sports.Persistence;

namespace TuCuota.Api.Portal;

/// <summary>
/// R5.3 — Portal del responsable (SPEC-016, D1–D3). Acceso por DNI del jugador + OTP al correo vinculado; la sesión sólo
/// identifica al responsable y cada lectura se recorta a sus vínculos vigentes en ese momento (AC-016-16).
/// </summary>
public static class GuardianPortalEndpoints
{
    public const string RateLimitPolicy = "portal-otp";
    private const string InvalidCode = "invalid_or_expired_code";
    private const int MaxPreviewFees = 60;
    private const string Notice = "El pago online todavía no está habilitado. Podés abonar estas cuotas en el club.";
    private const string OnlineNotice = "El pago online suma un cargo de servicio del 5%. En el club podés abonar sin ese cargo.";

    public static void MapGuardianPortalEndpoints(this WebApplication app)
    {
        var access = app.MapGroup("/api/portal/access").AllowAnonymous().RequireRateLimiting(RateLimitPolicy);
        access.MapPost("/start", StartAsync).WithName("StartGuardianPortalAccess").Produces<PortalAccessStartResponse>()
            .ProducesValidationProblem().Produces(400).Produces(429);
        access.MapPost("/code", RequestCodeAsync).WithName("RequestGuardianPortalCode").Produces<PortalCodeResponse>(202)
            .ProducesValidationProblem().Produces(400).Produces(429);
        access.MapPost("/verify", VerifyAsync).WithName("VerifyGuardianPortalCode").Produces<PortalMeResponse>()
            .Produces(400).Produces(429);

        var portal = app.MapGroup("/api/portal").RequireAuthorization(GuardianAuthentication.Policy);
        portal.MapGet("/antiforgery", (HttpContext context, IAntiforgery antiforgery) =>
        {
            var tokens = antiforgery.GetAndStoreTokens(context);
            return Results.Ok(new AntiforgeryTokenResponse(tokens.RequestToken!, tokens.HeaderName!));
        }).WithName("GetGuardianPortalAntiforgeryToken").Produces<AntiforgeryTokenResponse>().Produces(401);
        portal.MapGet("/me", MeAsync).WithName("GetGuardianPortalSession").Produces<PortalMeResponse>().Produces(401);
        portal.MapGet("/fees", FeesAsync).WithName("ListGuardianPortalFees").Produces<PortalFeesResponse>().Produces(401);
        portal.MapGet("/receipts", ReceiptsAsync).WithName("ListGuardianPortalReceipts").Produces<List<PortalReceiptResponse>>().Produces(401);
        portal.MapPost("/payment-preview", PreviewAsync).WithName("PreviewGuardianPortalPayment").Produces<PortalPaymentPreviewResponse>()
            .ProducesValidationProblem().Produces(400).Produces(401).Produces(422);
        portal.MapGet("/notification-preferences", ListPreferencesAsync).WithName("ListGuardianNotificationPreferences")
            .Produces<List<PortalNotificationPreferenceResponse>>().Produces(401);
        portal.MapPut("/notification-preferences", UpdatePreferenceAsync).WithName("UpdateGuardianNotificationPreference")
            .Produces<List<PortalNotificationPreferenceResponse>>().Produces(400).Produces(401).Produces(404).Produces(422);
        portal.MapDelete("/session", SignOutAsync).WithName("EndGuardianPortalSession").Produces(204).Produces(400).Produces(401);

        var mailbox = app.Services.GetRequiredService<IEmailDelivery>();
        if (mailbox is TestEmailMailbox testMailbox)
        {
            // D3: buzón de prueba visible para el piloto. Sólo existe cuando el proceso lo habilita y sólo lo leen administradores.
            app.MapGet("/api/dev/guardian-mailbox", (HttpContext context, TenantContext tenant) =>
            {
                var isSuperadmin = context.User.IsInRole("Superadministrator");
                var isClubAdmin = context.User.FindFirstValue("identity_type") == "tenant" && tenant.HasTenant;
                if (!isSuperadmin && !isClubAdmin) return Results.Forbid();
                return Results.Ok(testMailbox.Messages.Where(x => isSuperadmin || x.ClubId == tenant.ClubId).Take(50)
                    .Select(x => new GuardianMailboxMessageResponse(x.SentAt, x.Type, x.To, x.ClubName, x.Subject, x.Body, x.Code)).ToList());
            }).WithName("ListGuardianTestMailbox").Produces<List<GuardianMailboxMessageResponse>>().Produces(403);
        }
    }

    private static async Task<IResult> StartAsync(PortalAccessStartRequest request, HttpContext context, IAntiforgery antiforgery,
        AccessDbContext access, SportsDbContext sports, TenantContext tenant, GuardianPortalSecurity security, CancellationToken ct)
    {
        if (!await HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        var dni = NormalizeDni(request.Dni);
        if (dni is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["dni"] = ["Ingresá un DNI válido (sólo números)."] });
        var club = await FindClubAsync(access, request.ClubSlug, ct);
        var destinations = new List<PortalDestinationResponse>();
        if (club is not null)
        {
            await TenantDatabaseScope.BeginAsync(access, tenant, club.Id, ct);
            foreach (var guardian in await GuardiansForDniAsync(access, sports, club.Id, dni, ct))
                destinations.Add(new PortalDestinationResponse(security.DestinationId(club.Id, dni, guardian.Id), GuardianPortalSecurity.Mask(guardian.Email)));
        }
        // AC-016-01: un DNI desconocido (o un club inexistente) recibe la misma forma de respuesta que uno válido.
        if (destinations.Count == 0)
        {
            var synthetic = security.SyntheticDestination(club?.Id ?? Guid.Empty, dni);
            destinations.Add(new PortalDestinationResponse(synthetic.Id, synthetic.Masked));
        }
        return Results.Ok(new PortalAccessStartResponse(destinations.OrderBy(x => x.MaskedEmail, StringComparer.Ordinal).ToList()));
    }

    private static async Task<IResult> RequestCodeAsync(PortalCodeRequest request, HttpContext context, IAntiforgery antiforgery,
        AccessDbContext access, SportsDbContext sports, TenantContext tenant, GuardianPortalSecurity security, GuardianNotifier notifier, IEmailDelivery delivery,
        TimeProvider clock, CancellationToken ct)
    {
        if (!await HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        var dni = NormalizeDni(request.Dni);
        if (dni is null || string.IsNullOrWhiteSpace(request.DestinationId))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["dni"] = ["Ingresá un DNI válido y elegí un destino."] });
        var accepted = Results.Accepted(value: new PortalCodeResponse(Guid.NewGuid(), (int)GuardianPortalPolicy.CodeLifetime.TotalSeconds,
            (int)GuardianPortalPolicy.ResendCooldown.TotalSeconds));
        var club = await FindClubAsync(access, request.ClubSlug, ct);
        if (club is null) return accepted;
        await TenantDatabaseScope.BeginAsync(access, tenant, club.Id, ct);
        var guardian = (await GuardiansForDniAsync(access, sports, club.Id, dni, ct))
            .FirstOrDefault(x => security.DestinationId(club.Id, dni, x.Id) == request.DestinationId);
        if (guardian is null) return accepted;

        var now = clock.GetUtcNow();
        var dniHash = security.Hash("dni", club.Id.ToString("N"), dni);
        var recent = await access.GuardianOtpChallenges.Where(x => x.DniHash == dniHash && x.CreatedAt > now.AddHours(-1))
            .OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
        var latest = recent.FirstOrDefault();
        if (latest is not null && latest.GuardianId == guardian.Id && now - latest.CreatedAt < GuardianPortalPolicy.ResendCooldown
            && latest.ConsumedAt is null && latest.InvalidatedAt is null)
        {
            // Reenvío antes de 60 s: se devuelve el desafío vigente sin emitir otro código.
            return Results.Accepted(value: new PortalCodeResponse(latest.Id, (int)(latest.ExpiresAt - now).TotalSeconds,
                (int)Math.Ceiling((GuardianPortalPolicy.ResendCooldown - (now - latest.CreatedAt)).TotalSeconds)));
        }
        if (recent.Count >= GuardianPortalPolicy.MaxRequestsPerHour || (latest is not null && now - latest.CreatedAt < GuardianPortalPolicy.ResendCooldown))
        {
            // Límite por DNI: respuesta indistinguible, sin envío, con auditoría.
            access.FunctionalAuditEvents.Add(PortalAudit(context, club.Id, guardian.Id.ToString(), null, "guardian.otp.throttled", "Guardian",
                guardian.Id.ToString(), new { recent.Count }, "rejected"));
            await access.SaveChangesAsync(ct);
            await access.Database.CommitTransactionAsync(ct);
            return accepted;
        }

        foreach (var open in await access.GuardianOtpChallenges.Where(x => x.GuardianId == guardian.Id && x.ConsumedAt == null
                     && x.InvalidatedAt == null && x.ExpiresAt > now).ToListAsync(ct))
            open.InvalidatedAt = now;
        var code = GuardianPortalSecurity.NewCode();
        var challengeId = Guid.NewGuid();
        var stored = new GuardianOtpChallenge
        {
            Id = challengeId, ClubId = club.Id, GuardianId = guardian.Id, DniHash = dniHash, CreatedAt = now,
            ExpiresAt = now + GuardianPortalPolicy.CodeLifetime, FailedAttempts = 0, CodeHash = security.CodeHash(challengeId, code),
        };
        access.GuardianOtpChallenges.Add(stored);
        access.FunctionalAuditEvents.Add(PortalAudit(context, club.Id, guardian.Id.ToString(), null, "guardian.otp.requested", "GuardianOtpChallenge",
            stored.Id.ToString(), new { MaskedEmail = GuardianPortalSecurity.Mask(guardian.Email), delivery.Channel }));
        await access.SaveChangesAsync(ct);
        await access.Database.CommitTransactionAsync(ct);
        // ADR-0010: la entrega ocurre después del commit, fuera de la transacción.
        await notifier.NotifyAsync(club.Id, club.Name, NotificationCatalog.GuardianAccessCode, [new GuardianRecipient(guardian.Id, guardian.Email)],
            $"Tu código de acceso a {club.Name}",
            $"Tu código para ingresar al portal de {club.Name} es {code}. Vence en {(int)GuardianPortalPolicy.CodeLifetime.TotalMinutes} minutos. Si no lo pediste, ignorá este correo.",
            stored.Id.ToString(), ct, code);
        return Results.Accepted(value: new PortalCodeResponse(stored.Id, (int)GuardianPortalPolicy.CodeLifetime.TotalSeconds,
            (int)GuardianPortalPolicy.ResendCooldown.TotalSeconds));
    }

    private static async Task<IResult> VerifyAsync(PortalVerifyRequest request, HttpContext context, IAntiforgery antiforgery,
        AccessDbContext access, TenantContext tenant, GuardianPortalSecurity security, TimeProvider clock, CancellationToken ct)
    {
        if (!await HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        var code = (request.Code ?? string.Empty).Trim();
        var invalid = Results.BadRequest(new { code = InvalidCode });
        if (code.Length != GuardianPortalPolicy.CodeDigits || !code.All(char.IsAsciiDigit)) return invalid;
        var club = await FindClubAsync(access, request.ClubSlug, ct);
        if (club is null) return invalid;
        await TenantDatabaseScope.BeginAsync(access, tenant, club.Id, ct);
        var now = clock.GetUtcNow();
        var challenge = await access.GuardianOtpChallenges.SingleOrDefaultAsync(x => x.Id == request.ChallengeId, ct);
        if (challenge is null || challenge.ConsumedAt is not null || challenge.InvalidatedAt is not null || challenge.ExpiresAt <= now
            || challenge.FailedAttempts >= GuardianPortalPolicy.MaxFailedAttempts)
            return invalid;
        if (!security.CodeMatches(challenge.Id, code, challenge.CodeHash))
        {
            challenge.FailedAttempts++;
            if (challenge.FailedAttempts >= GuardianPortalPolicy.MaxFailedAttempts) challenge.InvalidatedAt = now;
            access.FunctionalAuditEvents.Add(PortalAudit(context, club.Id, challenge.GuardianId.ToString(), null,
                challenge.InvalidatedAt is null ? "guardian.otp.failed" : "guardian.otp.locked", "GuardianOtpChallenge", challenge.Id.ToString(),
                new { challenge.FailedAttempts }, "rejected"));
            await access.SaveChangesAsync(ct);
            // La respuesta es 4xx: se confirma explícitamente para que el intento fallido quede registrado.
            await access.Database.CommitTransactionAsync(ct);
            return invalid;
        }

        var guardian = await access.Guardians.SingleAsync(x => x.Id == challenge.GuardianId, ct);
        challenge.ConsumedAt = now;
        guardian.EmailVerifiedAt ??= now;
        guardian.UpdatedAt = now;
        var session = new GuardianSession
        {
            Id = Guid.NewGuid(), ClubId = club.Id, GuardianId = guardian.Id, CreatedAt = now, LastSeenAt = now,
            ExpiresAt = now + GuardianPortalPolicy.AbsoluteLifetime,
        };
        access.GuardianSessions.Add(session);
        access.FunctionalAuditEvents.Add(PortalAudit(context, club.Id, guardian.Id.ToString(), session.Id.ToString(), "guardian.portal.login",
            "GuardianSession", session.Id.ToString(), new { ChallengeId = challenge.Id }));
        await access.SaveChangesAsync(ct);
        var identity = new ClaimsIdentity(GuardianAuthentication.Scheme);
        identity.AddClaim(new Claim(ClaimTypes.NameIdentifier, guardian.Id.ToString()));
        identity.AddClaim(new Claim("identity_type", "guardian"));
        identity.AddClaim(new Claim("guardian_id", guardian.Id.ToString()));
        identity.AddClaim(new Claim("club_id", club.Id.ToString()));
        identity.AddClaim(new Claim("session_id", session.Id.ToString()));
        await context.SignInAsync(GuardianAuthentication.Scheme, new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = false, ExpiresUtc = session.ExpiresAt });
        await access.Database.CommitTransactionAsync(ct);
        return Results.Ok(new PortalMeResponse(guardian.Id, guardian.FullName, GuardianPortalSecurity.Mask(guardian.Email), club.Id, club.Name, club.Slug,
            session.ExpiresAt));
    }

    private static async Task<IResult> MeAsync(HttpContext context, AccessDbContext access, CancellationToken ct)
    {
        var (clubId, guardianId, sessionId) = Identity(context);
        var guardian = await access.Guardians.AsNoTracking().SingleAsync(x => x.Id == guardianId, ct);
        var club = await access.Clubs.AsNoTracking().SingleAsync(x => x.Id == clubId, ct);
        var session = await access.GuardianSessions.AsNoTracking().SingleAsync(x => x.Id == sessionId, ct);
        return Results.Ok(new PortalMeResponse(guardian.Id, guardian.FullName, GuardianPortalSecurity.Mask(guardian.Email), club.Id, club.Name, club.Slug,
            session.ExpiresAt));
    }

    private static async Task<IResult> FeesAsync(HttpContext context, AccessDbContext access, SportsDbContext sports, BillingDbContext billing,
        BillingClock clock, CancellationToken ct)
    {
        var (clubId, guardianId, _) = Identity(context);
        var asOf = clock.Today();
        var view = await LoadViewAsync(access, sports, billing, clubId, guardianId, asOf.AddMonths(-12), null, ct);
        var players = view.Enrollments.Select(e =>
        {
            var fees = view.Fees.Where(f => f.EnrollmentId == e.EnrollmentId).Select(f => ToFee(f, asOf))
                .OrderByDescending(f => f.Status != "Paid").ThenBy(f => f.Period).ToList();
            return new PortalPlayerResponse(e.EnrollmentId, e.PlayerName, e.DisciplineId, view.DisciplineNames.GetValueOrDefault(e.DisciplineId, ""),
                e.CategoryName, fees.Where(f => f.Status != "Paid").Sum(f => f.TotalDue), fees, e.Dni);
        }).OrderBy(x => x.PlayerName).ThenBy(x => x.DisciplineName).ToList();
        return Results.Ok(new PortalFeesResponse(asOf, "ARS", players.Sum(x => x.TotalDue), players));
    }

    /// <summary>
    /// CON-030 — "Mis facturas": pagos confirmados y no revertidos que cancelaron cuotas de jugadores con vínculo vigente.
    /// Cada comprobante muestra sólo las imputaciones de esos jugadores (AC-016-16), aunque el pago externo incluya otras.
    /// </summary>
    private static async Task<IResult> ReceiptsAsync(HttpContext context, AccessDbContext access, SportsDbContext sports, BillingDbContext billing,
        PaymentsDbContext payments, BillingClock clock, CancellationToken ct)
    {
        var (clubId, guardianId, _) = Identity(context);
        var view = await LoadViewAsync(access, sports, billing, clubId, guardianId, null, [], ct);
        if (view.Enrollments.Count == 0) return Results.Ok(new List<PortalReceiptResponse>());
        var enrollments = view.Enrollments.ToDictionary(x => x.EnrollmentId);
        var enrollmentIds = enrollments.Keys.ToArray();
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await TuCuota.Api.Payments.OnlineCheckoutService.ScopeAsync(payments, clubId, null, ct);
        var allocations = await (from allocation in payments.Allocations
                                 join payment in payments.Payments on allocation.PaymentId equals payment.Id
                                 where enrollmentIds.Contains(allocation.EnrollmentId) && payment.Status == PaymentStatuses.Confirmed
                                     && !payments.Reversals.Any(r => r.PaymentId == payment.Id)
                                 select new { allocation, payment }).AsNoTracking().ToListAsync(ct);
        var paymentIds = allocations.Select(x => x.payment.Id).Distinct().ToArray();
        var serviceCharges = await payments.Checkouts.AsNoTracking()
            .Where(x => x.GuardianId == guardianId && x.PaymentId != null && paymentIds.Contains(x.PaymentId.Value))
            .ToDictionaryAsync(x => x.PaymentId!.Value, x => x.ServiceCharge, ct);
        await transaction.CommitAsync(ct);
        var receipts = allocations.GroupBy(x => x.payment.Id).Select(group =>
        {
            var payment = group.First().payment;
            var items = group.Select(x => x.allocation).OrderBy(x => enrollments[x.EnrollmentId].PlayerName).ThenBy(x => x.Period)
                .Select(x => new PortalReceiptItemResponse(x.FeeId, enrollments[x.EnrollmentId].PlayerName,
                    view.DisciplineNames.GetValueOrDefault(x.DisciplineId, ""), x.Period, x.FeeAmount, x.LateCharge, x.Amount)).ToList();
            var feesTotal = items.Sum(x => x.Amount);
            var serviceCharge = serviceCharges.GetValueOrDefault(payment.Id);
            return new PortalReceiptResponse(payment.Id, payment.Id.ToString("N")[..8].ToUpperInvariant(), payment.PaidOn, payment.Origin, payment.Method,
                payment.Currency, feesTotal, serviceCharge, feesTotal + serviceCharge, items);
        }).OrderByDescending(x => x.PaidOn).ThenByDescending(x => x.Number).Take(100).ToList();
        return Results.Ok(receipts);
    }

    private static async Task<IResult> PreviewAsync(PortalPaymentPreviewRequest request, HttpContext context, IAntiforgery antiforgery,
        AccessDbContext access, SportsDbContext sports, BillingDbContext billing, BillingClock clock, CancellationToken ct)
    {
        if (!await HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        var feeIds = (request.FeeIds ?? []).Distinct().ToArray();
        if (feeIds.Length is 0 or > MaxPreviewFees)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["feeIds"] = [$"Elegí entre 1 y {MaxPreviewFees} cuotas."] });
        var (clubId, guardianId, _) = Identity(context);
        var asOf = clock.Today();
        var view = await LoadViewAsync(access, sports, billing, clubId, guardianId, null, feeIds, ct);
        // AC-016-16: una cuota ajena, pagada o de un vínculo revocado no se distingue de una inexistente.
        if (view.Fees.Count != feeIds.Length || view.Fees.Any(f => f.Status != FeeStatuses.Pending))
            return Results.UnprocessableEntity(new { code = "fee_not_available" });
        var enrollments = view.Enrollments.ToDictionary(x => x.EnrollmentId);
        var items = view.Fees.OrderBy(f => enrollments[f.EnrollmentId].PlayerName).ThenBy(f => f.Period).Select(f =>
        {
            var due = LateChargeCalculator.Calculate(f.DueDate, f.Amount, LateChargePolicySnapshot.From(f), asOf);
            var e = enrollments[f.EnrollmentId];
            var charge = ServiceChargePolicy.For(due.TotalDue);
            return new PortalPaymentPreviewItemResponse(f.Id, f.EnrollmentId, e.PlayerName, view.DisciplineNames.GetValueOrDefault(e.DisciplineId, ""),
                f.Period, f.DueDate, due.FeeAmount, due.LateCharge, due.TotalDue, charge, due.TotalDue + charge);
        }).ToList();
        var singleDiscipline = view.Fees.Select(f => f.DisciplineId).Distinct().Count() == 1;
        var online = context.RequestServices.GetService<IPaymentGateway>() is not null;
        var connected = true; string? unavailableReason = null;
        if (online && singleDiscipline && context.RequestServices.GetService<TuCuota.Api.Payments.GatewayConnectionService>() is { } connections)
        {
            // R6.3: sólo cobra online la disciplina con cuenta receptora operativa (SPEC-017).
            context.RequestServices.GetRequiredService<TenantContext>().SetDiscipline(clubId, view.Fees[0].DisciplineId);
            // R6.5: tampoco durante una suspensión temporal o un bloqueo global (SPEC-018); las cuotas siguen visibles y se pagan en el club.
            unavailableReason = (await connections.AvailabilityAsync(clubId, view.Fees[0].DisciplineId, ct)).Reason;
            connected = unavailableReason is null;
            online = connected;
        }
        var notice = !online ? (connected ? Notice : unavailableReason == "gateway_connection_unavailable"
                ? "Esta disciplina todavía no recibe pagos online. Podés abonar estas cuotas en el club."
                : "Los pagos online de esta disciplina están pausados momentáneamente. Podés abonar estas cuotas en el club.")
            : singleDiscipline ? OnlineNotice
            : "Para pagar online elegí cuotas de una sola disciplina. También podés abonarlas en el club.";
        var total = items.Sum(x => x.TotalDue); var serviceCharge = items.Sum(x => x.ServiceCharge);
        return Results.Ok(new PortalPaymentPreviewResponse(asOf, "ARS", items, total, online, notice, ServiceChargePolicy.Rate, serviceCharge,
            total + serviceCharge, singleDiscipline));
    }

    private static async Task<IResult> SignOutAsync(HttpContext context, IAntiforgery antiforgery, AccessDbContext access, TimeProvider clock,
        CancellationToken ct)
    {
        if (!await HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        var (clubId, guardianId, sessionId) = Identity(context);
        var session = await access.GuardianSessions.SingleAsync(x => x.Id == sessionId, ct);
        session.RevokedAt ??= clock.GetUtcNow();
        access.FunctionalAuditEvents.Add(PortalAudit(context, clubId, guardianId.ToString(), sessionId.ToString(), "guardian.portal.logout",
            "GuardianSession", sessionId.ToString(), new { }));
        await access.SaveChangesAsync(ct);
        await context.SignOutAsync(GuardianAuthentication.Scheme);
        return Results.NoContent();
    }

    private static async Task<IResult> ListPreferencesAsync(HttpContext context, NotificationsDbContext notifications, CancellationToken ct)
    {
        var (clubId, guardianId, _) = Identity(context);
        return Results.Ok(await PreferencesAsync(notifications, clubId, guardianId, ct));
    }

    /// <summary>D7: sólo los tipos informativos se pueden desactivar; el código de acceso es crítico.</summary>
    private static async Task<IResult> UpdatePreferenceAsync(UpdatePortalNotificationPreferenceRequest request, HttpContext context, IAntiforgery antiforgery,
        NotificationsDbContext notifications, AccessDbContext access, TimeProvider clock, CancellationToken ct)
    {
        if (!await HasValidAntiforgeryAsync(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        var type = NotificationCatalog.Find(request.Type ?? string.Empty);
        if (type is null) return Results.NotFound();
        if (!type.CanBeDisabled) return Results.UnprocessableEntity(new { code = "critical_notification" });
        var (clubId, guardianId, sessionId) = Identity(context);
        await BeginNotificationsAsync(notifications, clubId, ct);
        var now = clock.GetUtcNow();
        var preference = await notifications.Preferences.SingleOrDefaultAsync(x => x.RecipientId == guardianId && x.Type == type.Code, ct);
        if (preference is null)
            notifications.Preferences.Add(new NotificationPreference { ClubId = clubId, RecipientId = guardianId, Type = type.Code, Enabled = request.Enabled, UpdatedAt = now });
        else { preference.Enabled = request.Enabled; preference.UpdatedAt = now; }
        await notifications.SaveChangesAsync(ct);
        await notifications.Database.CommitTransactionAsync(ct);
        access.FunctionalAuditEvents.Add(PortalAudit(context, clubId, guardianId.ToString(), sessionId.ToString(), "guardian.notification-preference.updated",
            "NotificationPreference", type.Code, new { request.Enabled }));
        await access.SaveChangesAsync(ct);
        return Results.Ok(await PreferencesAsync(notifications, clubId, guardianId, ct));
    }

    private static async Task<List<PortalNotificationPreferenceResponse>> PreferencesAsync(NotificationsDbContext notifications, Guid clubId, Guid guardianId,
        CancellationToken ct)
    {
        await BeginNotificationsAsync(notifications, clubId, ct);
        var stored = await notifications.Preferences.AsNoTracking().Where(x => x.RecipientId == guardianId).ToDictionaryAsync(x => x.Type, x => x.Enabled, ct);
        await notifications.Database.CommitTransactionAsync(ct);
        return NotificationCatalog.All.Select(x => new PortalNotificationPreferenceResponse(x.Code, x.Label, !x.CanBeDisabled,
            !x.CanBeDisabled || stored.GetValueOrDefault(x.Code, true))).ToList();
    }

    private static async Task BeginNotificationsAsync(NotificationsDbContext notifications, Guid clubId, CancellationToken ct)
    {
        await notifications.Database.BeginTransactionAsync(ct);
        await notifications.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
    }

    internal sealed record LinkedEnrollment(Guid EnrollmentId, Guid DisciplineId, string PlayerName, string CategoryName, string Dni);
    internal sealed record PortalView(List<LinkedEnrollment> Enrollments, List<Fee> Fees, Dictionary<Guid, string> DisciplineNames);

    /// <summary>Lee vínculos vigentes (Sports) y cuotas (Billing) en una única instantánea; las disciplinas salen de Access.</summary>
    internal static async Task<PortalView> LoadViewAsync(AccessDbContext access, SportsDbContext sports, BillingDbContext billing, Guid clubId,
        Guid guardianId, DateOnly? paidSince, Guid[]? feeIds, CancellationToken ct)
    {
        var disciplineNames = await access.Disciplines.AsNoTracking().ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        var connection = billing.Database.GetDbConnection();
        await billing.Database.OpenConnectionAsync(ct);
        try
        {
            await using var transaction = await billing.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
            sports.Database.SetDbConnection(connection);
            await sports.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);
            await billing.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
            await billing.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {string.Empty}, true)", ct);
            var enrollments = await (from link in sports.GuardianLinks
                                     join enrollment in sports.Enrollments on new { link.ClubId, link.DisciplineId, Id = link.EnrollmentId }
                                         equals new { enrollment.ClubId, enrollment.DisciplineId, enrollment.Id }
                                     join profile in sports.PlayerProfiles on new { enrollment.ClubId, Id = enrollment.ProfileId }
                                         equals new { profile.ClubId, profile.Id }
                                     join category in sports.Categories on new { enrollment.ClubId, enrollment.DisciplineId, Id = enrollment.CategoryId }
                                         equals new { category.ClubId, category.DisciplineId, category.Id }
                                     join player in sports.Players on profile.PlayerId equals player.Id
                                     where link.GuardianId == guardianId && link.RevokedAt == null
                                     select new LinkedEnrollment(enrollment.Id, enrollment.DisciplineId, profile.FirstName + " " + profile.LastName, category.Name,
                                         player.NormalizedDni))
                .AsNoTracking().Distinct().ToListAsync(ct);
            var enrollmentIds = enrollments.Select(x => x.EnrollmentId).ToArray();
            var query = billing.Fees.AsNoTracking().Where(x => enrollmentIds.Contains(x.EnrollmentId));
            if (feeIds is not null) query = query.Where(x => feeIds.Contains(x.Id));
            if (paidSince is DateOnly since) query = query.Where(x => x.Status == FeeStatuses.Pending || x.Period >= since);
            var fees = await query.ToListAsync(ct);
            await transaction.RollbackAsync(ct);
            return new PortalView(enrollments, fees, disciplineNames);
        }
        finally
        {
            await billing.Database.CloseConnectionAsync();
        }
    }

    private static PortalFeeResponse ToFee(Fee fee, DateOnly asOf)
    {
        if (fee.Status == FeeStatuses.Paid)
            return new PortalFeeResponse(fee.Id, fee.Period, fee.DueDate, fee.Amount, 0m, 0m, "Paid", fee.SettledAt);
        var due = LateChargeCalculator.Calculate(fee.DueDate, fee.Amount, LateChargePolicySnapshot.From(fee), asOf);
        return new PortalFeeResponse(fee.Id, fee.Period, fee.DueDate, due.FeeAmount, due.LateCharge, due.TotalDue,
            due.IsOverdue ? "Overdue" : "Pending", null);
    }

    internal static (Guid ClubId, Guid GuardianId, Guid SessionId) Identity(HttpContext context) => (
        Guid.Parse(context.User.FindFirstValue("club_id")!), Guid.Parse(context.User.FindFirstValue("guardian_id")!),
        Guid.Parse(context.User.FindFirstValue("session_id")!));

    private static async Task<TuCuota.Modules.Access.Clubs.Club?> FindClubAsync(AccessDbContext access, string? slug, CancellationToken ct)
    {
        var normalized = (slug ?? string.Empty).Trim().ToLowerInvariant();
        if (normalized.Length is 0 or > 100) return null;
        return await access.Clubs.AsNoTracking().SingleOrDefaultAsync(x => x.Slug == normalized && x.IsActive, ct);
    }

    /// <summary>Responsables con vínculo vigente a una inscripción activa del jugador con ese DNI en el club.</summary>
    private static async Task<List<Guardian>> GuardiansForDniAsync(AccessDbContext access, SportsDbContext sports, Guid clubId, string dni,
        CancellationToken ct)
    {
        await sports.Database.BeginTransactionAsync(ct);
        await sports.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
        await sports.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {string.Empty}, true)", ct);
        var guardianIds = await (from player in sports.Players
                                 join profile in sports.PlayerProfiles on player.Id equals profile.PlayerId
                                 join enrollment in sports.Enrollments on new { profile.ClubId, ProfileId = profile.Id }
                                     equals new { enrollment.ClubId, enrollment.ProfileId }
                                 join link in sports.GuardianLinks on new { enrollment.ClubId, enrollment.DisciplineId, EnrollmentId = enrollment.Id }
                                     equals new { link.ClubId, link.DisciplineId, link.EnrollmentId }
                                 where player.NormalizedDni == dni && profile.ClubId == clubId && enrollment.IsActive && link.RevokedAt == null
                                 select link.GuardianId).Distinct().ToListAsync(ct);
        await sports.Database.CommitTransactionAsync(ct);
        return await access.Guardians.AsNoTracking().Where(x => guardianIds.Contains(x.Id)).OrderBy(x => x.NormalizedEmail).ToListAsync(ct);
    }

    private static string? NormalizeDni(string? value)
    {
        var normalized = new string((value ?? string.Empty).Where(c => !char.IsWhiteSpace(c) && c is not '.' and not '-' and not '/').ToArray());
        return normalized.Length is > 0 and <= 32 && normalized.All(char.IsAsciiDigit) ? normalized : null;
    }

    internal static async Task<bool> HasValidAntiforgeryAsync(IAntiforgery antiforgery, HttpContext context)
    { try { await antiforgery.ValidateRequestAsync(context); return true; } catch (AntiforgeryValidationException) { return false; } }

    private static FunctionalAuditEvent PortalAudit(HttpContext context, Guid clubId, string actorId, string? sessionId, string action,
        string resourceType, string resourceId, object values, string result = "succeeded") => new()
    {
        AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow, ClubId = clubId, ActorId = actorId, ActorType = "guardian",
        SessionId = sessionId, Module = "Access", Action = action, ResourceType = resourceType, ResourceId = resourceId, Result = result,
        NewValues = JsonSerializer.Serialize(values), CorrelationId = context.TraceIdentifier, Channel = "guardian-portal", SchemaVersion = 1,
    };
}
