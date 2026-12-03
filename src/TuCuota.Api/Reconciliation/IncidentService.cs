using Microsoft.EntityFrameworkCore;
using Npgsql;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Notifications.Domain;
using TuCuota.Modules.Notifications.Persistence;

namespace TuCuota.Api.Reconciliation;

/// <summary>Destinatario de una notificación interna, con su ámbito.</summary>
public sealed record InternalRecipient(Guid Id, string Role);

/// <summary>
/// R6.7 — Incidentes agrupados y notificaciones internas (SPEC-014, E13). Mismo tipo + disciplina + proveedor mientras haya uno abierto; una sola
/// notificación por incidente y destinatario, aun con reintentos o concurrencia. Nunca envía correo ni modifica operaciones originales.
/// </summary>
public sealed class IncidentService(NotificationsDbContext notifications, AccessDbContext access, TimeProvider clock)
{
    private const int MaxAttempts = 3;

    /// <summary>Registra una ocurrencia: abre el incidente o actualiza el abierto, y asegura la notificación de cada destinatario actual.</summary>
    public async Task<Incident> RaiseAsync(Guid clubId, Guid disciplineId, string provider, string type, string title, string detail, CancellationToken ct)
    {
        if (!IncidentTypes.All.Contains(type)) throw new ArgumentException($"Unknown incident type {type}.", nameof(type));
        var recipients = await RecipientsAsync(clubId, disciplineId, ct);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await RaiseOnceAsync(clubId, disciplineId, provider, type, title, detail, recipients, ct);
            }
            catch (DbUpdateException exception) when (attempt < MaxAttempts && exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
                || attempt < MaxAttempts && exception is DbUpdateConcurrencyException)
            {
                // Otro proceso abrió el mismo incidente al mismo tiempo: se reintenta como nueva ocurrencia (AC-014-07).
                notifications.ChangeTracker.Clear();
            }
        }
    }

    private async Task<Incident> RaiseOnceAsync(Guid clubId, Guid disciplineId, string provider, string type, string title, string detail,
        IReadOnlyList<InternalRecipient> recipients, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await notifications.Database.BeginTransactionAsync(ct);
        await ScopeAsync(clubId, ct);
        var incident = await notifications.Incidents.IgnoreQueryFilters().SingleOrDefaultAsync(x => x.ClubId == clubId && x.DisciplineId == disciplineId
            && x.Provider == provider && x.Type == type && x.Status == IncidentStatuses.Open, ct);
        if (incident is null)
        {
            incident = new Incident
            {
                Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, Provider = provider, Type = type, Status = IncidentStatuses.Open,
                Title = Cut(title, 200), Detail = Cut(detail, 1000), Occurrences = 1, OpenedAt = now, LastOccurredAt = now,
            };
            notifications.Incidents.Add(incident);
        }
        else
        {
            // AC-014-08: nueva ocurrencia del mismo incidente: se actualiza la información, sin duplicar notificaciones.
            incident.Occurrences++; incident.LastOccurredAt = now; incident.Title = Cut(title, 200); incident.Detail = Cut(detail, 1000); incident.Version++;
        }
        await notifications.SaveChangesAsync(ct);
        var existing = await notifications.InternalNotifications.IgnoreQueryFilters().Where(x => x.IncidentId == incident.Id).ToListAsync(ct);
        foreach (var notice in existing)
        {
            notice.Title = incident.Title; notice.Detail = incident.Detail; notice.UpdatedAt = now;
        }
        foreach (var recipient in recipients.Where(r => existing.All(e => e.RecipientId != r.Id)))
        {
            notifications.InternalNotifications.Add(new InternalNotification
            {
                Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, IncidentId = incident.Id, RecipientId = recipient.Id,
                RecipientRole = recipient.Role, Type = type, Title = incident.Title, Detail = incident.Detail, CreatedAt = now, UpdatedAt = now,
            });
        }
        await notifications.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        notifications.ChangeTracker.Clear();
        return incident;
    }

    /// <summary>
    /// Resuelve el incidente abierto (si existe). Sus notificaciones pasan a resueltas y salen de la vista activa sin crear otra (AC-014-10); la
    /// lectura no cambia (AC-014-11).
    /// </summary>
    public async Task<Incident?> ResolveAsync(Guid clubId, Guid disciplineId, string provider, string type, string source, string? actor, string? note,
        CancellationToken ct) =>
        await ResolveWhereAsync(clubId, x => x.DisciplineId == disciplineId && x.Provider == provider && x.Type == type, source, actor, note, ct);

    public async Task<Incident?> ResolveByIdAsync(Guid clubId, Guid incidentId, string actor, string note, CancellationToken ct) =>
        await ResolveWhereAsync(clubId, x => x.Id == incidentId, IncidentResolutionSources.Superadministrator, actor, note, ct);

    private async Task<Incident?> ResolveWhereAsync(Guid clubId, System.Linq.Expressions.Expression<Func<Incident, bool>> match, string source, string? actor,
        string? note, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await using var transaction = await notifications.Database.BeginTransactionAsync(ct);
        await ScopeAsync(clubId, ct);
        var incident = await notifications.Incidents.IgnoreQueryFilters().Where(x => x.ClubId == clubId && x.Status == IncidentStatuses.Open)
            .Where(match).SingleOrDefaultAsync(ct);
        if (incident is null) { await transaction.RollbackAsync(ct); return null; }
        incident.Status = IncidentStatuses.Resolved; incident.ResolvedAt = now; incident.ResolvedBy = actor; incident.ResolutionSource = source;
        incident.ResolutionNote = note is null ? null : Cut(note, 500); incident.Version++;
        await notifications.InternalNotifications.IgnoreQueryFilters().Where(x => x.IncidentId == incident.Id && x.ResolvedAt == null)
            .ExecuteUpdateAsync(x => x.SetProperty(n => n.ResolvedAt, now), ct);
        await notifications.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        notifications.ChangeTracker.Clear();
        return incident;
    }

    /// <summary>Historial visible del destinatario en un club, desde lo más reciente (AC-014-13/14).</summary>
    public async Task<List<(InternalNotification Notice, Incident Incident)>> ListAsync(Guid clubId, Guid recipientId, bool activeOnly, CancellationToken ct)
    {
        await using var transaction = await notifications.Database.BeginTransactionAsync(ct);
        await ScopeAsync(clubId, ct);
        var rows = await notifications.InternalNotifications.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.ClubId == clubId && x.RecipientId == recipientId && (!activeOnly || x.ResolvedAt == null))
            .Join(notifications.Incidents.IgnoreQueryFilters().AsNoTracking(), n => n.IncidentId, i => i.Id, (n, i) => new { n, i })
            .OrderByDescending(x => x.n.UpdatedAt).Take(200).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return rows.Select(x => (x.n, x.i)).ToList();
    }

    public async Task<bool> MarkReadAsync(Guid clubId, Guid recipientId, Guid notificationId, CancellationToken ct)
    {
        await using var transaction = await notifications.Database.BeginTransactionAsync(ct);
        await ScopeAsync(clubId, ct);
        var found = await notifications.InternalNotifications.IgnoreQueryFilters()
            .AnyAsync(x => x.Id == notificationId && x.ClubId == clubId && x.RecipientId == recipientId, ct);
        if (found)
            await notifications.InternalNotifications.IgnoreQueryFilters()
                .Where(x => x.Id == notificationId && x.RecipientId == recipientId && x.ReadAt == null)
                .ExecuteUpdateAsync(x => x.SetProperty(n => n.ReadAt, clock.GetUtcNow()), ct);
        await transaction.CommitAsync(ct);
        return found;
    }

    /// <summary>Administradores activos de la disciplina y superadministradores (SPEC-010). Asociar no concede acceso al recurso (SPEC-014).</summary>
    public async Task<List<InternalRecipient>> RecipientsAsync(Guid clubId, Guid disciplineId, CancellationToken ct)
    {
        var owns = access.Database.CurrentTransaction is null;
        if (owns) await access.Database.BeginTransactionAsync(ct);
        try
        {
            await access.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
            var admins = await access.AdministrativeAccounts.AsNoTracking().IgnoreQueryFilters()
                .Where(x => x.ClubId == clubId && x.DisciplineId == disciplineId && x.Role == "DisciplineAdministrator" && x.IsActive)
                .Select(x => x.Id).ToListAsync(ct);
            var supers = await access.PlatformAdministrators.AsNoTracking().Where(x => x.IsActive).Select(x => x.Id).ToListAsync(ct);
            return admins.Select(x => new InternalRecipient(x, "DisciplineAdministrator"))
                .Concat(supers.Select(x => new InternalRecipient(x, "Superadministrator"))).ToList();
        }
        finally
        {
            if (owns) await access.Database.CommitTransactionAsync(ct);
        }
    }

    private Task<int> ScopeAsync(Guid clubId, CancellationToken ct) =>
        notifications.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);

    private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];
}
