using System.Globalization;
using Microsoft.EntityFrameworkCore;
using TuCuota.Api.Portal;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Notifications.Domain;
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Sports.Persistence;

namespace TuCuota.Api.Payments;

/// <summary>
/// R5.5 — Aviso informativo "pago externo registrado" (D7) y, desde R6.2, "pago online aprobado", a los responsables con vínculo
/// vigente y correo verificado de los jugadores alcanzados. Se ejecuta después del commit del pago, en un ámbito propio.
/// </summary>
public sealed partial class ExternalPaymentNotifications(IServiceScopeFactory scopes, GuardianNotifier notifier, ILogger<ExternalPaymentNotifications> logger)
{
    private static readonly CultureInfo Argentina = CultureInfo.GetCultureInfo("es-AR");

    public async Task NotifyAsync(Payment payment, IReadOnlyList<PaymentAllocation> allocations, CancellationToken cancellationToken)
    {
        try
        {
            await DeliverAsync(payment, allocations, cancellationToken);
        }
#pragma warning disable CA1031 // El aviso es posterior al commit del pago y nunca debe afectarlo.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailure(logger, payment.Id, exception);
        }
    }

    /// <summary>Entrega sin capturar errores: la usa el outbox de pagos para reintentar.</summary>
    public async Task DeliverAsync(Payment payment, IReadOnlyList<PaymentAllocation> allocations, CancellationToken cancellationToken)
    {
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<TenantContext>().SetDiscipline(payment.ClubId, payment.DisciplineId);
            var sports = scope.ServiceProvider.GetRequiredService<SportsDbContext>();
            var access = scope.ServiceProvider.GetRequiredService<AccessDbContext>();
            var enrollmentIds = allocations.Select(x => x.EnrollmentId).Distinct().ToArray();

            await using (var transaction = await sports.Database.BeginTransactionAsync(cancellationToken))
            {
                await sports.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {payment.ClubId.ToString()}, true)", cancellationToken);
                await sports.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {payment.DisciplineId.ToString()}, true)", cancellationToken);
                var links = await (from link in sports.GuardianLinks
                                   join enrollment in sports.Enrollments on new { link.ClubId, link.DisciplineId, Id = link.EnrollmentId }
                                       equals new { enrollment.ClubId, enrollment.DisciplineId, enrollment.Id }
                                   join profile in sports.PlayerProfiles on new { enrollment.ClubId, Id = enrollment.ProfileId } equals new { profile.ClubId, profile.Id }
                                   where enrollmentIds.Contains(link.EnrollmentId) && link.RevokedAt == null
                                   select new { link.GuardianId, link.EnrollmentId, PlayerName = profile.FirstName + " " + profile.LastName })
                    .AsNoTracking().ToListAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                if (links.Count == 0) return;

                string clubName; Dictionary<Guid, string> emails;
                await using (var accessTransaction = await access.Database.BeginTransactionAsync(cancellationToken))
                {
                    await access.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {payment.ClubId.ToString()}, true)", cancellationToken);
                    var guardianIds = links.Select(x => x.GuardianId).Distinct().ToArray();
                    // Sólo correos verificados por un OTP (D2): un correo cargado pero nunca confirmado no recibe avisos.
                    emails = await access.Guardians.AsNoTracking().Where(x => guardianIds.Contains(x.Id) && x.EmailVerifiedAt != null)
                        .ToDictionaryAsync(x => x.Id, x => x.Email, cancellationToken);
                    clubName = await access.Clubs.AsNoTracking().Where(x => x.Id == payment.ClubId).Select(x => x.Name).SingleAsync(cancellationToken);
                    await accessTransaction.CommitAsync(cancellationToken);
                }

                foreach (var group in links.Where(x => emails.ContainsKey(x.GuardianId)).GroupBy(x => x.GuardianId))
                {
                    var lines = group.DistinctBy(x => x.EnrollmentId).Select(link =>
                    {
                        var periods = allocations.Where(a => a.EnrollmentId == link.EnrollmentId).OrderBy(a => a.Period)
                            .Select(a => a.Period.ToString("MM/yyyy", CultureInfo.InvariantCulture));
                        return $"{link.PlayerName}: cuotas {string.Join(", ", periods)}";
                    });
                    var online = payment.Origin == PaymentOrigins.Gateway;
                    var body = (online
                            ? $"Se aprobó el pago online de {payment.Amount.ToString("N2", Argentina)} {payment.Currency} en {clubName} el {payment.PaidOn:dd/MM/yyyy}.\n"
                            : $"{clubName} registró un pago de {payment.Amount.ToString("N2", Argentina)} {payment.Currency} el {payment.PaidOn:dd/MM/yyyy}.\n")
                        + string.Join("\n", lines) + "\nPodés ver el detalle en el portal del responsable.";
                    await notifier.NotifyAsync(payment.ClubId, clubName, online ? NotificationCatalog.OnlinePaymentApproved : NotificationCatalog.ExternalPaymentRegistered,
                        [new GuardianRecipient(group.Key, emails[group.Key])], online ? $"{clubName}: pago online aprobado" : $"{clubName}: pago registrado", body,
                        payment.Id.ToString(), cancellationToken);
                }
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "External payment notification for {PaymentId} could not be processed.")]
    private static partial void LogFailure(ILogger logger, Guid paymentId, Exception exception);
}
