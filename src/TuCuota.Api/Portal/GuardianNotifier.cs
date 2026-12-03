using Microsoft.EntityFrameworkCore;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Notifications.Domain;
using TuCuota.Modules.Notifications.Persistence;

namespace TuCuota.Api.Portal;

public sealed record GuardianRecipient(Guid GuardianId, string Email);

/// <summary>
/// R5.5 — Notificaciones mínimas a responsables (D7). Respeta preferencias de los tipos informativos, entrega por el canal
/// configurado y registra cada intento en Notifications sin guardar el contenido. Se llama después del commit de la operación
/// que la origina; una falla de notificación nunca revierte esa operación.
/// </summary>
public sealed partial class GuardianNotifier(IServiceScopeFactory scopes, IEmailDelivery delivery, TimeProvider clock, ILogger<GuardianNotifier> logger)
{
    public async Task NotifyAsync(Guid clubId, string clubName, NotificationType type, IReadOnlyCollection<GuardianRecipient> recipients,
        string subject, string body, string? relatedResourceId, CancellationToken cancellationToken, string? code = null)
    {
        if (recipients.Count == 0) return;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            scope.ServiceProvider.GetRequiredService<TenantContext>().SetClub(clubId);
            var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", cancellationToken);
            var ids = recipients.Select(x => x.GuardianId).ToArray();
            var disabled = type.CanBeDisabled
                ? (await db.Preferences.AsNoTracking().Where(x => x.Type == type.Code && !x.Enabled && ids.Contains(x.RecipientId))
                    .Select(x => x.RecipientId).ToListAsync(cancellationToken)).ToHashSet()
                : [];
            foreach (var recipient in recipients.DistinctBy(x => x.GuardianId))
            {
                var now = clock.GetUtcNow();
                var status = NotificationDeliveryStatuses.SkippedByPreference;
                if (!disabled.Contains(recipient.GuardianId))
                {
                    var delivered = await delivery.DeliverAsync(new OutboundEmail(now, clubId, type.Code, recipient.Email, clubName, subject, body, code),
                        cancellationToken);
                    status = delivered ? NotificationDeliveryStatuses.Delivered : NotificationDeliveryStatuses.NotDelivered;
                }
                db.Deliveries.Add(new NotificationDelivery
                {
                    Id = Guid.NewGuid(), ClubId = clubId, Type = type.Code, RecipientId = recipient.GuardianId,
                    RecipientMasked = GuardianPortalSecurity.Mask(recipient.Email), Channel = delivery.Channel, Status = status,
                    RelatedResourceId = relatedResourceId, CreatedAt = now,
                });
            }
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
#pragma warning disable CA1031 // La notificación es posterior al commit y nunca debe revertir ni romper la operación de origen.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogFailure(logger, type.Code, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Guardian notification {Type} could not be processed.")]
    private static partial void LogFailure(ILogger logger, string type, Exception exception);
}
