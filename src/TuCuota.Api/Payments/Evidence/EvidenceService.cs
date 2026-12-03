using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Payments.Persistence;

namespace TuCuota.Api.Payments.Evidence;

/// <summary>Quién actúa: administrador de la disciplina o superadministrador, con su sesión vigente.</summary>
public sealed record PaymentsActor(string Id, string Role, string? SessionId, string CorrelationId)
{
    public bool IsSuperadministrator => string.Equals(Role, "Superadministrator", StringComparison.Ordinal);
}

public enum EvidenceUploadFailure
{
    None, CheckoutNotFound, CheckoutNotUncertain, InvalidKind, Empty, TooLarge, UnsupportedType, PreviousNotFound, PreviousNotCurrent, ReasonRequired,
}

public sealed record EvidenceUploadResult(EvidenceUploadFailure Failure, FinancialEvidence? Evidence);

public enum EvidenceAccessFailure { None, NotFound, FileDeleted, Expired, Forbidden, Corrupted }

public sealed record EvidenceAccess(EvidenceAccessFailure Failure, string? Token, DateTimeOffset? ExpiresAt);

public sealed record EvidenceDownload(EvidenceAccessFailure Failure, FinancialEvidence? Evidence, byte[]? Content);

/// <summary>
/// R6.6 — Evidencia financiera (SPEC-020; E9–E10). Archivos PDF, JPG o PNG de hasta 10 MB, validados por su contenido real, cifrados y guardados
/// en un repositorio privado aislado por club y disciplina. Nunca se sobrescriben: corregir crea una versión nueva con motivo. Las descargas
/// usan accesos temporales de 5 minutos, sólo para quien los pidió, y cada uso revalida permisos y queda auditado.
/// </summary>
public sealed partial class EvidenceService(PaymentsDbContext payments, IEvidenceStore store, EvidenceCipher cipher, PaymentsNotices notices,
    TenantContext tenant, TimeProvider clock, ILogger<EvidenceService> logger)
{
    public async Task<EvidenceUploadResult> UploadAsync(Guid clubId, Guid disciplineId, Guid checkoutId, string? kind, string? fileName, byte[] content,
        Guid? replacesId, string? reason, PaymentsActor actor, CancellationToken ct)
    {
        if (kind is null || !EvidenceKinds.All.Contains(kind)) return new(EvidenceUploadFailure.InvalidKind, null);
        if (content.Length == 0) return new(EvidenceUploadFailure.Empty, null);
        if (content.Length > EvidencePolicy.MaxBytes) return new(EvidenceUploadFailure.TooLarge, null);
        var contentType = EvidencePolicy.DetectContentType(content);
        if (contentType is null) return new(EvidenceUploadFailure.UnsupportedType, null);
        reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (replacesId is not null && reason is not { Length: >= 3 and <= 500 }) return new(EvidenceUploadFailure.ReasonRequired, null);

        // Validación previa sin bloquear: el objeto se sube fuera de la transacción.
        FinancialEvidence? previous;
        await using (var transaction = await payments.Database.BeginTransactionAsync(ct))
        {
            await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
            var checkout = await payments.Checkouts.AsNoTracking().SingleOrDefaultAsync(x => x.Id == checkoutId, ct);
            if (checkout is null) return new(EvidenceUploadFailure.CheckoutNotFound, null);
            // Evidencia nueva sólo para un pago incierto; las correcciones también después de resolverlo (SPEC-020).
            if (checkout.Status != CheckoutStatuses.Uncertain && !(replacesId is not null && checkout.Status == CheckoutStatuses.Released))
                return new(EvidenceUploadFailure.CheckoutNotUncertain, null);
            previous = replacesId is null ? null
                : await payments.Evidence.AsNoTracking().SingleOrDefaultAsync(x => x.Id == replacesId && x.CheckoutId == checkoutId, ct);
            await transaction.CommitAsync(ct);
        }
        if (replacesId is not null && previous is null) return new(EvidenceUploadFailure.PreviousNotFound, null);
        if (previous is { ReplacedAt: not null } or { FileDeletedAt: not null }) return new(EvidenceUploadFailure.PreviousNotCurrent, null);

        var now = clock.GetUtcNow();
        var id = Guid.NewGuid();
        var storageKey = $"{clubId:N}/{disciplineId:N}/{checkoutId:N}/{id:N}";
        var (sealedContent, wrappedKey) = cipher.Seal(id, content);
        await store.PutAsync(storageKey, sealedContent, ct);
        var evidence = new FinancialEvidence
        {
            Id = id, ClubId = clubId, DisciplineId = disciplineId, CheckoutId = checkoutId, RootId = previous?.RootId ?? id, PreviousVersionId = previous?.Id,
            Version = (previous?.Version ?? 0) + 1, Kind = kind, FileName = SafeFileName(fileName, contentType), ContentType = contentType,
            SizeBytes = content.Length, Sha256 = Convert.ToHexStringLower(SHA256.HashData(content)), StorageKey = storageKey, WrappedKey = wrappedKey,
            CorrectionReason = previous is null ? null : reason, UploadedBy = actor.Id, UploadedByRole = actor.Role, UploadedAt = now,
        };
        UncertainResolution? flagged = null;
        try
        {
            await using var transaction = await payments.Database.BeginTransactionAsync(ct);
            await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
            if (previous is not null)
            {
                var current = await payments.Evidence.FromSqlInterpolated($"SELECT * FROM payments.evidence WHERE \"Id\" = {previous.Id} FOR UPDATE").SingleAsync(ct);
                if (current.ReplacedAt is not null || current.FileDeletedAt is not null)
                {
                    await transaction.RollbackAsync(ct);
                    await DeleteOrphanAsync(storageKey, ct);
                    return new(EvidenceUploadFailure.PreviousNotCurrent, null);
                }
                current.ReplacedAt = now; current.ReplacedById = id;
                // AC-020-13/14: corregir evidencia usada en una resolución no la cambia; la señala para revisión.
                flagged = await payments.UncertainResolutions.SingleOrDefaultAsync(x => x.CheckoutId == checkoutId && x.EvidenceIds.Contains(previous.Id), ct);
                if (flagged is not null && flagged.FlaggedAt is null)
                {
                    flagged.FlaggedAt = now; flagged.FlagReason = $"evidence_corrected:{id}";
                    payments.AuditEvents.Add(Audit(clubId, disciplineId, actor, "payment.uncertain.resolution_flagged", "UncertainResolution",
                        flagged.Id.ToString(), null, new { flagged.FlagReason, EvidenceId = previous.Id, CorrectedBy = id }));
                }
                else flagged = null;
            }
            payments.Evidence.Add(evidence);
            payments.AuditEvents.Add(Audit(clubId, disciplineId, actor, previous is null ? "payment.evidence.uploaded" : "payment.evidence.corrected",
                "FinancialEvidence", id.ToString(), previous is null ? null : new { PreviousVersionId = previous.Id, previous.Version },
                new { evidence.CheckoutId, evidence.Kind, evidence.ContentType, evidence.SizeBytes, evidence.Sha256, evidence.Version, evidence.CorrectionReason }));
            await payments.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            payments.ChangeTracker.Clear();
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            payments.ChangeTracker.Clear();
            await DeleteOrphanAsync(storageKey, ct);
            return new(EvidenceUploadFailure.PreviousNotCurrent, null);
        }
        if (flagged is not null)
            await notices.NotifySuperadministratorsAsync(clubId, "payment.uncertain.review", "Resolución para revisar",
                "Se corrigió una evidencia usada en una resolución excepcional de pago incierto. La resolución no cambió; revisala en TuCuota.", ct);
        return new(EvidenceUploadFailure.None, evidence);
    }

    public async Task<List<FinancialEvidence>> ListAsync(Guid clubId, Guid disciplineId, IReadOnlyCollection<Guid> checkoutIds, CancellationToken ct)
    {
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
        var items = await payments.Evidence.AsNoTracking().Where(x => checkoutIds.Contains(x.CheckoutId))
            .OrderBy(x => x.UploadedAt).ThenBy(x => x.Version).ToListAsync(ct);
        await transaction.CommitAsync(ct);
        return items;
    }

    /// <summary>Acceso temporal para quien lo pide, dentro de su ámbito. Fuera de ámbito se rechaza y se audita (AC-020-06).</summary>
    public async Task<EvidenceAccess> CreateAccessAsync(Guid clubId, Guid disciplineId, Guid evidenceId, PaymentsActor actor, CancellationToken ct)
    {
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, clubId, disciplineId, ct);
        var evidence = await payments.Evidence.AsNoTracking().SingleOrDefaultAsync(x => x.Id == evidenceId, ct);
        if (evidence is null || evidence.FileDeletedAt is not null)
        {
            payments.AuditEvents.Add(Audit(clubId, disciplineId, actor, "payment.evidence.access_denied", "FinancialEvidence", evidenceId.ToString(), null,
                new { Reason = evidence is null ? "not_found_in_scope" : "file_deleted" }, "rejected"));
            await payments.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            payments.ChangeTracker.Clear();
            return new(evidence is null ? EvidenceAccessFailure.NotFound : EvidenceAccessFailure.FileDeleted, null, null);
        }
        var token = Base64Url(RandomNumberGenerator.GetBytes(32));
        var now = clock.GetUtcNow();
        var grant = new EvidenceAccessGrant
        {
            Id = Guid.NewGuid(), TokenHash = Hash(token), ClubId = clubId, DisciplineId = disciplineId, EvidenceId = evidenceId, ActorId = actor.Id,
            CreatedAt = now, ExpiresAt = now + EvidencePolicy.AccessLifetime,
        };
        payments.EvidenceAccessGrants.Add(grant);
        payments.AuditEvents.Add(Audit(clubId, disciplineId, actor, "payment.evidence.access_granted", "FinancialEvidence", evidenceId.ToString(), null,
            new { GrantId = grant.Id, grant.ExpiresAt, evidence.CheckoutId }));
        await payments.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        payments.ChangeTracker.Clear();
        return new(EvidenceAccessFailure.None, token, grant.ExpiresAt);
    }

    /// <summary>
    /// Descarga con un acceso temporal: vence a los 5 minutos, sólo sirve a quien lo pidió y revalida su ámbito actual. Un enlace nunca reemplaza
    /// la sesión (SPEC-020).
    /// </summary>
    public async Task<EvidenceDownload> DownloadAsync(string token, PaymentsActor actor, Guid? tenantClubId, Guid? tenantDisciplineId, CancellationToken ct)
    {
        var hash = Hash(token);
        var grant = await payments.EvidenceAccessGrants.AsNoTracking().SingleOrDefaultAsync(x => x.TokenHash == hash, ct);
        if (grant is null) return new(EvidenceAccessFailure.NotFound, null, null);
        var now = clock.GetUtcNow();
        var inScope = actor.IsSuperadministrator || (tenantClubId == grant.ClubId && tenantDisciplineId == grant.DisciplineId);
        var failure = !string.Equals(grant.ActorId, actor.Id, StringComparison.Ordinal) || !inScope ? EvidenceAccessFailure.Forbidden
            : grant.ExpiresAt <= now ? EvidenceAccessFailure.Expired : EvidenceAccessFailure.None;
        FinancialEvidence? evidence = null; byte[]? content = null;
        // El superadministrador no tiene ámbito propio: se fija el del acceso ya validado.
        if (actor.IsSuperadministrator && !tenant.HasTenant) tenant.SetDiscipline(grant.ClubId, grant.DisciplineId);
        if (failure == EvidenceAccessFailure.None)
        {
            await using (var read = await payments.Database.BeginTransactionAsync(ct))
            {
                await OnlineCheckoutService.ScopeAsync(payments, grant.ClubId, grant.DisciplineId, ct);
                evidence = await payments.Evidence.AsNoTracking().SingleOrDefaultAsync(x => x.Id == grant.EvidenceId, ct);
                await read.CommitAsync(ct);
            }
            if (evidence is null || evidence.FileDeletedAt is not null) failure = EvidenceAccessFailure.FileDeleted;
            else
            {
                var sealedContent = await store.GetAsync(evidence.StorageKey, ct);
                try { content = sealedContent is null ? null : cipher.Open(evidence.Id, sealedContent, evidence.WrappedKey); }
                catch (CryptographicException) { content = null; }
                if (content is null || !string.Equals(Convert.ToHexStringLower(SHA256.HashData(content)), evidence.Sha256, StringComparison.Ordinal))
                {
                    LogCorrupted(logger, evidence.Id);
                    failure = EvidenceAccessFailure.Corrupted; content = null;
                }
            }
        }
        await using var transaction = await payments.Database.BeginTransactionAsync(ct);
        await OnlineCheckoutService.ScopeAsync(payments, grant.ClubId, grant.DisciplineId, ct);
        if (failure == EvidenceAccessFailure.None)
            await payments.EvidenceAccessGrants.Where(x => x.Id == grant.Id).ExecuteUpdateAsync(x => x.SetProperty(g => g.Downloads, g => g.Downloads + 1), ct);
        payments.AuditEvents.Add(Audit(grant.ClubId, grant.DisciplineId, actor,
            failure == EvidenceAccessFailure.None ? "payment.evidence.downloaded" : "payment.evidence.access_denied", "FinancialEvidence",
            grant.EvidenceId.ToString(), null, new { GrantId = grant.Id, Reason = failure == EvidenceAccessFailure.None ? null : failure.ToString() },
            failure == EvidenceAccessFailure.None ? "succeeded" : "rejected"));
        await payments.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        payments.ChangeTracker.Clear();
        return new(failure, failure == EvidenceAccessFailure.None ? evidence : null, content);
    }

    /// <summary>
    /// Retención (SPEC-020): elimina el archivo vencido si no hay causa de preservación (pago todavía incierto, resolución señalada o
    /// discrepancia abierta). La fila, la operación, la resolución y la auditoría permanecen.
    /// </summary>
    public async Task<int> ApplyRetentionAsync(Guid clubId, int years, CancellationToken ct)
    {
        var threshold = clock.GetUtcNow().AddYears(-years);
        List<FinancialEvidence> due;
        await using (var transaction = await payments.Database.BeginTransactionAsync(ct))
        {
            await OnlineCheckoutService.ScopeAsync(payments, clubId, null, ct);
            due = await payments.Evidence.AsNoTracking().Where(x => x.FileDeletedAt == null && x.UploadedAt <= threshold
                    && !payments.Checkouts.Any(c => c.Id == x.CheckoutId && c.Status == CheckoutStatuses.Uncertain)
                    && !payments.UncertainResolutions.Any(r => r.CheckoutId == x.CheckoutId && r.FlaggedAt != null)
                    && !payments.Discrepancies.Any(d => d.CheckoutId == x.CheckoutId && d.Status == "Open"))
                .OrderBy(x => x.UploadedAt).Take(100).ToListAsync(ct);
            await transaction.CommitAsync(ct);
        }
        foreach (var evidence in due)
        {
            await store.DeleteAsync(evidence.StorageKey, ct);
            await using var transaction = await payments.Database.BeginTransactionAsync(ct);
            await OnlineCheckoutService.ScopeAsync(payments, evidence.ClubId, evidence.DisciplineId, ct);
            var now = clock.GetUtcNow();
            await payments.Evidence.Where(x => x.Id == evidence.Id && x.FileDeletedAt == null)
                .ExecuteUpdateAsync(x => x.SetProperty(e => e.FileDeletedAt, now), ct);
            payments.AuditEvents.Add(Audit(evidence.ClubId, evidence.DisciplineId, new PaymentsActor("system:retention", "system", null, $"retention:{evidence.Id:N}"),
                "payment.evidence.file_deleted", "FinancialEvidence", evidence.Id.ToString(), null,
                new { evidence.CheckoutId, evidence.UploadedAt, RetentionYears = years, evidence.Sha256 }));
            await payments.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            payments.ChangeTracker.Clear();
        }
        return due.Count;
    }

    /// <summary>Período global vigente (versión más reciente) o el aprobado en E10.</summary>
    public async Task<EvidenceRetentionSetting> RetentionAsync(CancellationToken ct) =>
        await payments.EvidenceRetentionSettings.AsNoTracking().OrderByDescending(x => x.SetAt).FirstOrDefaultAsync(ct) ?? EvidenceRetentionSetting.Default();

    public Task<List<EvidenceRetentionSetting>> RetentionHistoryAsync(CancellationToken ct) =>
        payments.EvidenceRetentionSettings.AsNoTracking().OrderByDescending(x => x.SetAt).ToListAsync(ct);

    /// <summary>AC-020-01: el superadministrador cambia el período global; cada versión conserva valor, motivo, responsable y fecha.</summary>
    public async Task<EvidenceRetentionSetting> SetRetentionAsync(int years, string reason, string actorId, CancellationToken ct)
    {
        var previous = await RetentionAsync(ct);
        var now = clock.GetUtcNow();
        if (now <= previous.SetAt) now = previous.SetAt.AddTicks(10);
        var setting = new EvidenceRetentionSetting { Id = Guid.NewGuid(), Years = years, Reason = reason, SetBy = actorId, SetAt = now };
        payments.EvidenceRetentionSettings.Add(setting);
        await payments.SaveChangesAsync(ct);
        payments.ChangeTracker.Clear();
        LogRetentionChanged(logger, previous.Years, years, actorId);
        return setting;
    }

    private async Task DeleteOrphanAsync(string key, CancellationToken ct)
    {
        try { await store.DeleteAsync(key, ct); }
#pragma warning disable CA1031 // Un objeto huérfano cifrado no es accesible; queda en el log para limpieza.
        catch (Exception exception) when (!ct.IsCancellationRequested) { LogOrphan(logger, key, exception); }
#pragma warning restore CA1031
    }

    internal static PaymentsAuditEvent Audit(Guid clubId, Guid disciplineId, PaymentsActor actor, string action, string resourceType, string resourceId,
        object? previous, object values, string result = "succeeded") => new()
    {
        AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow, ClubId = clubId, DisciplineId = disciplineId, ActorId = actor.Id,
        ActorType = actor.Role, SessionId = actor.SessionId, Action = action, ResourceType = resourceType, ResourceId = resourceId, Result = result,
        PreviousValues = previous is null ? null : JsonSerializer.Serialize(previous), NewValues = JsonSerializer.Serialize(values),
        CorrelationId = actor.CorrelationId.Length > 64 ? actor.CorrelationId[..64] : actor.CorrelationId, SchemaVersion = 1,
    };

    private static string SafeFileName(string? fileName, string contentType)
    {
        var name = Path.GetFileName(fileName ?? string.Empty);
        var builder = new StringBuilder();
        foreach (var c in name) if (char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or ' ') builder.Append(c);
        name = builder.ToString().Trim();
        var extension = contentType switch { "application/pdf" => ".pdf", "image/png" => ".png", _ => ".jpg" };
        if (name.Length == 0) name = "evidencia";
        if (name.Length > 150) name = name[..150];
        return name.EndsWith(extension, StringComparison.OrdinalIgnoreCase) ? name : name + extension;
    }

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    [LoggerMessage(Level = LogLevel.Information, Message = "Evidence retention changed from {Previous} to {Years} years by {Actor}.")]
    private static partial void LogRetentionChanged(ILogger logger, int previous, int years, string actor);

    [LoggerMessage(Level = LogLevel.Error, Message = "Evidence {EvidenceId} failed integrity verification.")]
    private static partial void LogCorrupted(ILogger logger, Guid evidenceId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Orphan evidence object {Key} could not be deleted.")]
    private static partial void LogOrphan(ILogger logger, string key, Exception exception);
}
