using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Sports.Auditing;
using TuCuota.Modules.Sports.Importing;
using TuCuota.Modules.Sports.Persistence;

namespace TuCuota.Api.Sports;

public static class SportsImportEndpoints
{
    private const long MaximumFileSize = 5 * 1024 * 1024;
    public static void MapSportsImportEndpoints(this WebApplication app)
    {
        app.MapGet("/api/sports/imports", async (HttpContext context, SportsDbContext sports, TenantContext tenant, CancellationToken ct) =>
        {
            if (context.User.FindFirstValue("identity_type") != "tenant" || !tenant.HasTenant) return Results.Forbid();
            await Begin(sports, tenant.ClubId, tenant.DisciplineId, ct);
            var batches = await sports.ImportBatches.AsNoTracking().OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
            var result = batches.Select(batch => Response(batch, [])).ToList(); await sports.Database.CommitTransactionAsync(ct); return Results.Ok(result);
        }).RequireAuthorization("ClubAdministrator").WithName("ListSportsImportBatches")
            .Produces<List<SportsImportBatchResponse>>().Produces(403);

        app.MapGet("/api/sports/imports/{batchId:guid}", async (Guid batchId, HttpContext context,
            SportsDbContext sports, TenantContext tenant, CancellationToken ct) =>
        {
            if (context.User.FindFirstValue("identity_type") != "tenant" || !tenant.HasTenant) return Results.Forbid();
            await Begin(sports, tenant.ClubId, tenant.DisciplineId, ct); var result = await FindResponse(sports, batchId, ct);
            if (result is null) { await sports.Database.RollbackTransactionAsync(ct); return Results.NotFound(); }
            await sports.Database.CommitTransactionAsync(ct); return Results.Ok(result);
        }).RequireAuthorization("ClubAdministrator").WithName("GetSportsImportBatch")
            .Produces<SportsImportBatchResponse>().Produces(403).Produces(404);

        app.MapPost("/api/sports/imports/preview", async (IFormFile file, HttpContext context, IAntiforgery antiforgery,
            SportsDbContext sports, TenantContext tenant, CancellationToken ct) =>
        {
            if (context.User.FindFirstValue("identity_type") != "tenant" || !tenant.HasTenant || tenant.DisciplineId is null) return Results.Forbid();
            try { await antiforgery.ValidateRequestAsync(context); } catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
            return await Preview(file, context, sports, tenant.ClubId, tenant.DisciplineId.Value, ct);
        }).RequireAuthorization("DisciplineAdministrator").WithName("PreviewSportsImport")
            .WithMetadata(new RequestSizeLimitAttribute(6 * 1024 * 1024))
            .Accepts<IFormFile>("multipart/form-data").Produces<SportsImportBatchResponse>(201).Produces(400).Produces(403).Produces(409);
    }

    private static async Task<IResult> Preview(IFormFile file, HttpContext context, SportsDbContext sports,
        Guid clubId, Guid disciplineId, CancellationToken ct)
    {
        var extension = Path.GetExtension(file.FileName); var originalName = Path.GetFileName(file.FileName);
        if (!string.Equals(extension, ".xlsx", StringComparison.OrdinalIgnoreCase) || originalName.Length is < 1 or > 255 || file.Length is <= 0 or > MaximumFileSize)
            return Results.BadRequest(new { code = "invalid_xlsx_file" });
        byte[] content; await using (var input = file.OpenReadStream()) { using var memory = new MemoryStream(); await input.CopyToAsync(memory, ct); content = memory.ToArray(); }
        var hash = Convert.ToHexStringLower(SHA256.HashData(content)); var parsed = XlsxSportsImportParser.Parse(content);
        if (parsed.ErrorCode is not null) return Results.BadRequest(new { code = parsed.ErrorCode });
        await Begin(sports, clubId, disciplineId, ct);
        var existing = await sports.ImportBatches.SingleOrDefaultAsync(x => x.FileHash == hash, ct);
        if (existing is not null) { var existingResponse = await FindResponse(sports, existing.Id, ct); await sports.Database.CommitTransactionAsync(ct); return Results.Ok(existingResponse); }

        var categories = await sports.Categories.AsNoTracking().Where(x => x.IsActive).ToListAsync(ct);
        var categoryLookup = categories.GroupBy(x => NormalizeText(x.Name), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count() == 1 ? group.Single() : null, StringComparer.OrdinalIgnoreCase);
        var existingDnis = await (from enrollment in sports.Enrollments
                                  join profile in sports.PlayerProfiles on new { enrollment.ClubId, Id = enrollment.ProfileId } equals new { profile.ClubId, profile.Id }
                                  join player in sports.Players on profile.PlayerId equals player.Id
                                  select player.NormalizedDni).ToHashSetAsync(StringComparer.Ordinal, ct);
        var dniCounts = parsed.Rows.Select(row => NormalizeDni(Value(row, "DNI"))).Where(value => value is not null)
            .GroupBy(value => value!, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        var batch = new SportsImportBatch { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId, FileHash = hash,
            OriginalFileName = originalName, UploadedBy = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!, TotalRows = parsed.Rows.Count,
            ValidRows = 0, DuplicateRows = 0, ErrorRows = 0, CreatedAt = DateTimeOffset.UtcNow };
        sports.ImportBatches.Add(batch);
        foreach (var source in parsed.Rows)
        {
            var dni = NormalizeDni(Value(source, "DNI")); var first = Clean(Value(source, "NOMBRE")); var last = Clean(Value(source, "APELLIDO"));
            var categoryName = Clean(Value(source, "CATEGORIA")); var birthText = Clean(Value(source, "FECHANACIMIENTO")); var birth = XlsxSportsImportParser.ParseDate(birthText);
            var phone = Clean(Value(source, "TELEFONO")); var email = Clean(Value(source, "EMAIL")); var guardian = Clean(Value(source, "TUTOR"));
            string classification; string? error = null; TuCuota.Modules.Sports.Registry.SportsCategory? category = null;
            if (dni is null || InvalidRequired(first) || InvalidRequired(last) || InvalidRequired(categoryName)) error = "invalid_required_fields";
            else if (birthText is not null && birth is null) error = "invalid_birth_date";
            else if (phone?.Length > 100 || email?.Length > 320 || guardian?.Length > 200) error = "optional_field_too_long";
            else if (!categoryLookup.TryGetValue(NormalizeText(categoryName!), out category) || category is null) error = "category_not_found_or_ambiguous";
            if (error is not null) { classification = "error"; batch.ErrorRows++; }
            else if (dniCounts[dni!] > 1) { classification = "duplicate"; error = "duplicate_dni_in_file"; batch.DuplicateRows++; }
            else if (existingDnis.Contains(dni!)) { classification = "duplicate"; error = "enrollment_already_exists"; batch.DuplicateRows++; }
            else { classification = "valid"; batch.ValidRows++; }
            sports.ImportRows.Add(new SportsImportRow { Id = Guid.NewGuid(), ClubId = clubId, DisciplineId = disciplineId,
                BatchId = batch.Id, RowNumber = source.RowNumber, Classification = classification, ErrorCode = error,
                NormalizedDni = dni, FirstName = first, LastName = last, CategoryName = categoryName, CategoryId = category?.Id,
                BirthDate = birth, Phone = phone, Email = email, GuardianName = guardian });
        }
        sports.AuditEvents.Add(new SportsAuditEvent { AuditId = Guid.NewGuid(), OccurredAt = batch.CreatedAt, ClubId = clubId,
            DisciplineId = disciplineId, ActorId = batch.UploadedBy, ActorType = context.User.FindFirstValue(ClaimTypes.Role)!,
            SessionId = context.User.FindFirstValue("session_id"), Action = "sports-import.previewed", ResourceType = "SportsImportBatch",
            ResourceId = batch.Id.ToString(), Result = "succeeded", NewValues = JsonSerializer.Serialize(new { batch.FileHash, batch.OriginalFileName, batch.TotalRows, batch.ValidRows, batch.DuplicateRows, batch.ErrorRows }),
            CorrelationId = context.TraceIdentifier, SchemaVersion = 1 });
        await sports.SaveChangesAsync(ct); var response = await FindResponse(sports, batch.Id, ct); await sports.Database.CommitTransactionAsync(ct);
        return Results.Created($"/api/sports/imports/{batch.Id}", response);
    }

    private static async Task<SportsImportBatchResponse?> FindResponse(SportsDbContext sports, Guid id, CancellationToken ct)
    {
        var batch = await sports.ImportBatches.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, ct); if (batch is null) return null;
        var rows = await sports.ImportRows.AsNoTracking().Where(x => x.BatchId == id).OrderBy(x => x.RowNumber)
            .Select(x => new SportsImportRowResponse(x.RowNumber, x.Classification, x.ErrorCode, x.NormalizedDni, x.FirstName,
                x.LastName, x.CategoryName, x.CategoryId, x.BirthDate, x.Phone, x.Email, x.GuardianName)).ToListAsync(ct);
        return Response(batch, rows);
    }
    private static SportsImportBatchResponse Response(SportsImportBatch batch, IReadOnlyList<SportsImportRowResponse> rows) =>
        new(batch.Id, batch.OriginalFileName, batch.FileHash, batch.TotalRows, batch.ValidRows, batch.DuplicateRows, batch.ErrorRows, batch.UploadedBy, batch.CreatedAt, rows);
    private static string Value(XlsxSportsImportParser.ParsedRow row, string key) => row.Values.TryGetValue(key, out var value) ? value : string.Empty;
    private static bool InvalidRequired(string? value) => value is null || value.Length > 200;
    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    private static string NormalizeText(string value) => string.Concat(value.Where(character => !char.IsWhiteSpace(character))).ToUpperInvariant();
    private static string? NormalizeDni(string value) { var normalized = new string(value.Where(character => !char.IsWhiteSpace(character) && character is not '.' and not '-' and not '/').ToArray()); return normalized.Length is > 0 and <= 32 && normalized.All(char.IsAsciiDigit) ? normalized : null; }
    private static async Task Begin(SportsDbContext sports, Guid clubId, Guid? disciplineId, CancellationToken ct) { await sports.Database.BeginTransactionAsync(ct); await sports.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct); await sports.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {(disciplineId?.ToString() ?? string.Empty)}, true)", ct); }
}
