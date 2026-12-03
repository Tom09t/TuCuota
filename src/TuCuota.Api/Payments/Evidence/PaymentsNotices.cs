using Microsoft.EntityFrameworkCore;
using TuCuota.Api.Portal;
using TuCuota.Modules.Access.Persistence;

namespace TuCuota.Api.Payments.Evidence;

/// <summary>Avisos administrativos de pagos online: administradores de la disciplina y superadministradores. Un aviso fallido no deshace nada.</summary>
public sealed partial class PaymentsNotices(AccessDbContext access, IEmailDelivery email, TimeProvider clock, ILogger<PaymentsNotices> logger)
{
    public async Task NotifyDisciplineAsync(Guid clubId, Guid disciplineId, string type, string subject, string text, CancellationToken ct)
    {
        var recipients = await InClubAsync(clubId, () => access.AdministrativeAccounts.AsNoTracking()
            .Where(x => x.ClubId == clubId && x.DisciplineId == disciplineId && x.Role == "DisciplineAdministrator" && x.IsActive)
            .Select(x => x.Email).ToListAsync(ct), ct);
        recipients.AddRange(await SuperadministratorsAsync(ct));
        await SendAsync(clubId, recipients, type, subject, text, ct);
    }

    public async Task NotifySuperadministratorsAsync(Guid clubId, string type, string subject, string text, CancellationToken ct) =>
        await SendAsync(clubId, await SuperadministratorsAsync(ct), type, subject, text, ct);

    private Task<List<string>> SuperadministratorsAsync(CancellationToken ct) =>
        access.PlatformAdministrators.AsNoTracking().Where(x => x.IsActive).Select(x => x.Email).ToListAsync(ct);

    private async Task SendAsync(Guid clubId, IEnumerable<string> recipients, string type, string subject, string text, CancellationToken ct)
    {
        var clubName = await InClubAsync(clubId, () => access.Clubs.AsNoTracking().IgnoreQueryFilters().Where(x => x.Id == clubId).Select(x => x.Name)
            .SingleAsync(ct), ct);
        foreach (var to in recipients.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                await email.DeliverAsync(new OutboundEmail(clock.GetUtcNow(), clubId, type, to, clubName, $"{subject} · {clubName}", text), ct);
            }
#pragma warning disable CA1031 // El aviso es posterior al cambio ya confirmado; queda en el log.
            catch (Exception exception) when (!ct.IsCancellationRequested)
#pragma warning restore CA1031
            {
                LogNoticeFailed(logger, type, exception);
            }
        }
    }

    private async Task<T> InClubAsync<T>(Guid clubId, Func<Task<T>> read, CancellationToken ct)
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

    [LoggerMessage(Level = LogLevel.Warning, Message = "Payments notice {Type} failed.")]
    private static partial void LogNoticeFailed(ILogger logger, string type, Exception exception);
}
