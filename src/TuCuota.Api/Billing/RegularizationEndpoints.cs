using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Billing.Services;
using TuCuota.Modules.Commercial.Persistence;
using TuCuota.Modules.Commercial.Services;
using TuCuota.Modules.Sports.Persistence;

namespace TuCuota.Api.Billing;

public sealed record RegularizationDependencies(BillingDbContext Db, SportsDbContext Sports, CommercialDbContext Commercial, TenantContext Tenant, IAntiforgery Antiforgery);

/// <summary>Regularización de meses suspendidos (SPEC-005, AC-005-17–19). La prepara y confirma el administrador de la disciplina.</summary>
public static class RegularizationEndpoints
{
    public static void MapRegularizationEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/billing/regularizations").RequireAuthorization("ClubAdministrator");
        group.MapGet("", List).WithName("ListFeeRegularizations").Produces<List<FeeRegularizationResponse>>().Produces(403);
        group.MapPost("", Prepare).RequireAuthorization("DisciplineAdministrator").WithName("PrepareFeeRegularization")
            .Produces<FeeRegularizationResponse>(201).Produces(400).Produces(403).Produces(409);
        group.MapPut("/items/{itemId:guid}", Review).RequireAuthorization("DisciplineAdministrator").WithName("ReviewFeeRegularizationItem")
            .Produces<FeeRegularizationResponse>().Produces(400).Produces(403).Produces(404).Produces(409);
        group.MapPost("/{regularizationId:guid}/confirm", Confirm).RequireAuthorization("DisciplineAdministrator").WithName("ConfirmFeeRegularization")
            .Produces<FeeRegularizationResponse>().Produces(400).Produces(403).Produces(404).Produces(409);
    }

    private static async Task<IResult> List([AsParameters] RegularizationDependencies d, CancellationToken ct)
    {
        if (!d.Tenant.HasTenant) return Results.Forbid();
        await d.Db.Database.BeginTransactionAsync(ct);
        await d.Db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {d.Tenant.ClubId.ToString()}, true)", ct);
        var discipline = d.Tenant.DisciplineId?.ToString() ?? string.Empty;
        await d.Db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {discipline}, true)", ct);
        var regularizations = await d.Db.Regularizations.AsNoTracking().OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
        var result = new List<FeeRegularizationResponse>();
        foreach (var item in regularizations) result.Add(await ToResponse(item, d, ct));
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> Prepare(HttpContext context, [AsParameters] RegularizationDependencies d, CancellationToken ct)
    {
        if (await Guard(context, d) is { } guard) return guard;
        var clubId = d.Tenant.ClubId; var disciplineId = d.Tenant.DisciplineId!.Value;
        await d.Commercial.Database.BeginTransactionAsync(ct);
        await d.Commercial.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
        var months = await new SettlementService(d.Commercial).RegularizationMonthsAsync(disciplineId, ct);
        await d.Commercial.Database.CommitTransactionAsync(ct);
        if (months.Count == 0) return Results.Conflict(new { code = "regularization_not_enabled", message = "No hay meses de suspensión comercial habilitados para regularizar." });

        await Begin(d.Db, d.Tenant, ct);
        var configuration = await d.Db.Configurations.AsNoTracking().SingleOrDefaultAsync(ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        if (configuration is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["regularization"] = ["La disciplina no tiene calendario de cuotas."] });
        var zone = TimeZoneInfo.FindSystemTimeZoneById(configuration.TimeZoneId);

        await Begin(d.Sports, d.Tenant, ct);
        var enrollments = await d.Sports.Enrollments.AsNoTracking().ToListAsync(ct);
        var changes = await d.Sports.CategoryChanges.AsNoTracking().OrderBy(x => x.ChangedAt).ToListAsync(ct);
        await d.Sports.Database.CommitTransactionAsync(ct);
        var snapshots = new Dictionary<DateOnly, IReadOnlyCollection<BillingEnrollmentSnapshot>>();
        foreach (var month in months)
        {
            // Misma elegibilidad que la generación automática: habilitada al comienzo del día de generación del período.
            var start = new DateTimeOffset(month.ToDateTime(TimeOnly.MinValue), zone.GetUtcOffset(month.ToDateTime(TimeOnly.MinValue))).ToUniversalTime();
            var generationDate = BillingCalendar.DateInMonth(month.Year, month.Month, configuration.GenerationDay).ToDateTime(TimeOnly.MinValue);
            var cutoff = new DateTimeOffset(generationDate, zone.GetUtcOffset(generationDate)).ToUniversalTime();
            snapshots[month] = enrollments.Where(x => x.CreatedAt < cutoff && (x.IsActive || (x.InactivatedAt != null && x.InactivatedAt >= cutoff)))
                .Select(x => new BillingEnrollmentSnapshot(x.Id, changes.FirstOrDefault(c => c.EnrollmentId == x.Id && c.ChangedAt >= start)?.PreviousCategoryId ?? x.CategoryId))
                .ToList();
        }
        await Begin(d.Db, d.Tenant, ct);
        var result = await new FeeRegularizationService(d.Db).PrepareAsync(clubId, disciplineId, snapshots, Actor(context), ct);
        return await Finish(result, d, ct, created: true);
    }

    private static async Task<IResult> Review(Guid itemId, ReviewRegularizationItemRequest request, HttpContext context, [AsParameters] RegularizationDependencies d, CancellationToken ct)
    {
        if (await Guard(context, d) is { } guard) return guard;
        await Begin(d.Db, d.Tenant, ct);
        var result = await new FeeRegularizationService(d.Db).ReviewItemAsync(itemId, request.DueDate, request.Excluded, request.Reason, request.ExpectedVersion, Actor(context), ct);
        return await Finish(result, d, ct);
    }

    private static async Task<IResult> Confirm(Guid regularizationId, ConfirmRegularizationRequest request, HttpContext context, [AsParameters] RegularizationDependencies d, CancellationToken ct)
    {
        if (await Guard(context, d) is { } guard) return guard;
        await Begin(d.Db, d.Tenant, ct);
        var result = await new FeeRegularizationService(d.Db).ConfirmAsync(regularizationId, request.ExpectedVersion, Actor(context), ct);
        return await Finish(result, d, ct);
    }

    private static async Task<IResult> Finish(RegularizationResult result, RegularizationDependencies d, CancellationToken ct, bool created = false)
    {
        if (result.Outcome != BenefitOutcome.Succeeded)
        {
            await d.Db.Database.RollbackTransactionAsync(ct);
            return result.Outcome switch
            {
                BenefitOutcome.NotFound => Results.NotFound(),
                BenefitOutcome.Invalid => Results.ValidationProblem(new Dictionary<string, string[]> { ["regularization"] = [result.Error!] }),
                BenefitOutcome.StaleVersion => Results.Conflict(new { code = "stale_version", currentVersion = result.CurrentVersion }),
                _ => Results.Conflict(new { code = "regularization_conflict", message = result.Error }),
            };
        }
        var body = await ToResponse(result.Regularization!, d, ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        return created ? Results.Created($"/api/billing/regularizations/{body.Id}", body) : Results.Ok(body);
    }

    private static async Task<FeeRegularizationResponse> ToResponse(FeeRegularization x, RegularizationDependencies d, CancellationToken ct)
    {
        var items = await d.Db.RegularizationItems.AsNoTracking().Where(i => i.RegularizationId == x.Id).OrderBy(i => i.Period).ThenBy(i => i.EnrollmentId).ToListAsync(ct);
        return new(x.Id, x.Status, x.CreatedBy, x.CreatedAt, x.ConfirmedBy, x.ConfirmedAt, x.Version, items.Select(i => new FeeRegularizationItemResponse(i.Id, i.EnrollmentId,
            i.CategoryId, i.Period, i.DueDate, i.BaseAmount, i.Amount, i.Currency, i.BenefitId, i.BenefitKind, i.Excluded, i.ExclusionReason, i.FeeId, i.Version)).ToList());
    }

    private static async Task<IResult?> Guard(HttpContext context, RegularizationDependencies d)
    {
        if (!d.Tenant.HasTenant || d.Tenant.DisciplineId is null) return Results.Forbid();
        try { await d.Antiforgery.ValidateRequestAsync(context); return null; }
        catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    }

    private static async Task Begin(DbContext db, TenantContext tenant, CancellationToken ct)
    {
        await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {tenant.ClubId.ToString()}, true)", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {tenant.DisciplineId!.Value.ToString()}, true)", ct);
    }

    private static BillingActor Actor(HttpContext context) => new(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        context.User.FindFirstValue(ClaimTypes.Role)!, context.User.FindFirstValue("session_id"), context.TraceIdentifier);
}
