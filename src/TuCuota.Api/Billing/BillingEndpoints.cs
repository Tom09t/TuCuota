using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Billing.Services;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Sports.Persistence;

namespace TuCuota.Api.Billing;

public static class BillingEndpoints
{
    public static void MapBillingEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/billing").RequireAuthorization("ClubAdministrator");
        group.MapGet("/configuration", GetConfiguration).WithName("GetBillingConfiguration")
            .Produces<BillingConfigurationResponse>().Produces(403).Produces(404);
        group.MapGet("/configurations", ListConfigurations).WithName("ListBillingConfigurations")
            .Produces<List<BillingConfigurationResponse>>().Produces(403);
        group.MapPut("/configuration", UpdateConfiguration).RequireAuthorization("DisciplineAdministrator")
            .WithName("UpdateBillingConfiguration").Produces<BillingConfigurationResponse>().Produces(400).Produces(403).Produces(409);
        group.MapGet("/category-prices", ListPrices).WithName("ListCategoryPrices").Produces<List<CategoryPriceResponse>>().Produces(403);
        group.MapPut("/categories/{categoryId:guid}/price", UpdatePrice).RequireAuthorization("DisciplineAdministrator")
            .WithName("UpdateCategoryPrice").Produces<CategoryPriceResponse>().Produces(400).Produces(403).Produces(404).Produces(409);
        group.MapGet("/fees", ListFees).WithName("ListFees").Produces<List<FeeResponse>>().Produces(403);
        group.MapGet("/generation-runs", ListRuns).WithName("ListFeeGenerationRuns").Produces<List<FeeGenerationRunResponse>>().Produces(403);

        var global = app.MapGroup("/api/clubs/{clubId:guid}/disciplines/{disciplineId:guid}/billing").RequireAuthorization("Superadministrator");
        global.MapGet("/configuration", async (Guid clubId, Guid disciplineId, AccessDbContext access, BillingDbContext db, TenantContext tenant, CancellationToken ct) =>
            await PrepareGlobalScope(clubId, disciplineId, access, tenant, ct) ? await GetConfiguration(db, tenant, ct) : Results.NotFound())
            .WithName("GetBillingConfigurationAsSuperadministrator").Produces<BillingConfigurationResponse>().Produces(404);
        global.MapPut("/configuration", async (Guid clubId, Guid disciplineId, UpdateBillingConfigurationRequest request, HttpContext context,
            IAntiforgery antiforgery, AccessDbContext access, BillingDbContext db, TenantContext tenant, CancellationToken ct) =>
            await PrepareGlobalScope(clubId, disciplineId, access, tenant, ct) ? await UpdateConfiguration(request, context, antiforgery, db, tenant, ct) : Results.NotFound())
            .WithName("UpdateBillingConfigurationAsSuperadministrator").Produces<BillingConfigurationResponse>().Produces(404).Produces(409);
        global.MapGet("/category-prices", async (Guid clubId, Guid disciplineId, AccessDbContext access, BillingDbContext db, TenantContext tenant, CancellationToken ct) =>
            await PrepareGlobalScope(clubId, disciplineId, access, tenant, ct) ? await ListPrices(db, tenant, ct) : Results.NotFound())
            .WithName("ListCategoryPricesAsSuperadministrator").Produces<List<CategoryPriceResponse>>().Produces(404);
        global.MapPut("/categories/{categoryId:guid}/price", async (Guid clubId, Guid disciplineId, Guid categoryId, UpdateCategoryPriceRequest request,
            HttpContext context, IAntiforgery antiforgery, AccessDbContext access, BillingDbContext db, SportsDbContext sports, TenantContext tenant, BillingClock clock, CancellationToken ct) =>
            await PrepareGlobalScope(clubId, disciplineId, access, tenant, ct) ? await UpdatePrice(categoryId, request, context, antiforgery, db, sports, tenant, clock, ct) : Results.NotFound())
            .WithName("UpdateCategoryPriceAsSuperadministrator").Produces<CategoryPriceResponse>().Produces(404).Produces(409);
        global.MapGet("/fees", async (Guid clubId, Guid disciplineId, AccessDbContext access, BillingDbContext db, TenantContext tenant, CancellationToken ct) =>
            await PrepareGlobalScope(clubId, disciplineId, access, tenant, ct) ? await ListFees(db, tenant, ct) : Results.NotFound())
            .WithName("ListFeesAsSuperadministrator").Produces<List<FeeResponse>>().Produces(404);
        global.MapGet("/generation-runs", async (Guid clubId, Guid disciplineId, AccessDbContext access, BillingDbContext db, TenantContext tenant, CancellationToken ct) =>
            await PrepareGlobalScope(clubId, disciplineId, access, tenant, ct) ? await ListRuns(db, tenant, ct) : Results.NotFound())
            .WithName("ListFeeGenerationRunsAsSuperadministrator").Produces<List<FeeGenerationRunResponse>>().Produces(404);
    }

    private static async Task<IResult> ListConfigurations(BillingDbContext db, TenantContext tenant, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Results.Forbid(); await BeginRead(db, tenant, ct);
        var items = await db.Configurations.AsNoTracking().OrderBy(x => x.DisciplineId).ToListAsync(ct);
        await db.Database.CommitTransactionAsync(ct); return Results.Ok(items.Select(ToResponse).ToList());
    }

    private static async Task<IResult> GetConfiguration(BillingDbContext db, TenantContext tenant, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Results.Forbid(); await BeginRead(db, tenant, ct);
        var item = await db.Configurations.AsNoTracking().SingleOrDefaultAsync(ct); await db.Database.CommitTransactionAsync(ct);
        return item is null ? Results.NotFound() : Results.Ok(ToResponse(item));
    }

    private static async Task<IResult> UpdateConfiguration(UpdateBillingConfigurationRequest request, HttpContext context,
        IAntiforgery antiforgery, BillingDbContext db, TenantContext tenant, CancellationToken ct)
    {
        if (!Valid(tenant)) return Results.Forbid(); if (!await Validate(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (request.GenerationDay is < 1 or > 31 || request.DueDay is < 1 or > 31)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["days"] = ["Los días deben estar entre 1 y 31."] });
        if (request.DueDay < request.GenerationDay)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["dueDay"] = ["El día de vencimiento no puede ser anterior al día de generación."] });
        await Begin(db, tenant, ct); var now = DateTimeOffset.UtcNow; var item = await db.Configurations.SingleOrDefaultAsync(ct);
        object? previous = null;
        if (item is null)
        {
            if (request.ExpectedVersion != 0) { await db.Database.RollbackTransactionAsync(ct); return Results.Conflict(new { code = "stale_version" }); }
            item = new DisciplineBillingConfiguration { Id = Guid.NewGuid(), ClubId = tenant.ClubId, DisciplineId = tenant.DisciplineId!.Value,
                GenerationDay = request.GenerationDay, DueDay = request.DueDay, TimeZoneId = "America/Argentina/Buenos_Aires", Version = 1, CreatedAt = now, UpdatedAt = now };
            db.Configurations.Add(item);
        }
        else
        {
            if (item.Version != request.ExpectedVersion) { await db.Database.RollbackTransactionAsync(ct); return Results.Conflict(new { code = "stale_version", currentVersion = item.Version }); }
            previous = new { item.GenerationDay, item.DueDay, item.TimeZoneId, item.Version };
            item.GenerationDay = request.GenerationDay; item.DueDay = request.DueDay; item.Version++; item.UpdatedAt = now;
        }
        Audit(db, context, tenant, "billing.configuration.updated", "DisciplineBillingConfiguration", item.Id, previous,
            new { item.GenerationDay, item.DueDay, item.TimeZoneId, item.Version });
        await db.SaveChangesAsync(ct); await db.Database.CommitTransactionAsync(ct); return Results.Ok(ToResponse(item));
    }

    private static async Task<IResult> ListPrices(BillingDbContext db, TenantContext tenant, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Results.Forbid(); await BeginRead(db, tenant, ct);
        var result = await db.CategoryPrices.AsNoTracking().OrderBy(x => x.CategoryId).ThenByDescending(x => x.EffectiveFrom)
            .Select(x => new CategoryPriceResponse(x.Id, x.CategoryId, x.Amount, x.Currency, x.EffectiveFrom, x.CreatedAt)).ToListAsync(ct);
        await db.Database.CommitTransactionAsync(ct); return Results.Ok(result);
    }

    private static async Task<IResult> UpdatePrice(Guid categoryId, UpdateCategoryPriceRequest request, HttpContext context,
        IAntiforgery antiforgery, BillingDbContext db, SportsDbContext sports, TenantContext tenant, BillingClock clock, CancellationToken ct)
    {
        if (!Valid(tenant)) return Results.Forbid(); if (!await Validate(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        if (request.Amount < 0 || decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero) != request.Amount)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["amount"] = ["El importe debe ser no negativo y admitir como máximo dos decimales."] });
        await sports.Database.BeginTransactionAsync(ct); await Scope(sports, tenant, ct);
        var categoryExists = await sports.Categories.AsNoTracking().AnyAsync(x => x.Id == categoryId && x.IsActive, ct);
        await sports.Database.CommitTransactionAsync(ct); if (!categoryExists) return Results.NotFound();
        await Begin(db, tenant, ct); var now = clock.GetUtcNow();
        var timeZoneId = await db.Configurations.Select(x => x.TimeZoneId).SingleOrDefaultAsync(ct) ?? BillingCalendar.DefaultTimeZoneId;
        var today = BillingCalendar.LocalDate(now, timeZoneId);
        var hasAny = await db.CategoryPrices.AnyAsync(x => x.CategoryId == categoryId, ct);
        var effective = hasAny ? new DateOnly(today.Year, today.Month, 1).AddMonths(1) : new DateOnly(today.Year, today.Month, 1);
        var existing = await db.CategoryPrices.SingleOrDefaultAsync(x => x.CategoryId == categoryId && x.EffectiveFrom == effective, ct);
        var actor = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        if (existing is not null)
        {
            // Una versión todavía no aplicada a ninguna cuota puede corregirse; una ya aplicada es histórica.
            if (await db.Fees.AnyAsync(x => x.CategoryPriceVersionId == existing.Id, ct))
            { await db.Database.RollbackTransactionAsync(ct); return Results.Conflict(new { code = "price_version_already_applied", effectiveFrom = effective }); }
            var previousAmount = existing.Amount; existing.Amount = request.Amount; existing.ChangedBy = actor;
            Audit(db, context, tenant, "category-price.version-corrected", "CategoryPriceVersion", existing.Id, new { existing.CategoryId, Amount = previousAmount, existing.Currency, existing.EffectiveFrom },
                new { existing.CategoryId, existing.Amount, existing.Currency, existing.EffectiveFrom });
            await db.SaveChangesAsync(ct); await db.Database.CommitTransactionAsync(ct);
            return Results.Ok(new CategoryPriceResponse(existing.Id, existing.CategoryId, existing.Amount, existing.Currency, existing.EffectiveFrom, existing.CreatedAt));
        }
        var item = new CategoryPriceVersion { Id = Guid.NewGuid(), ClubId = tenant.ClubId, DisciplineId = tenant.DisciplineId!.Value,
            CategoryId = categoryId, Amount = request.Amount, Currency = "ARS", EffectiveFrom = effective, ChangedBy = actor, CreatedAt = now };
        db.CategoryPrices.Add(item); Audit(db, context, tenant, "category-price.version-created", "CategoryPriceVersion", item.Id, null,
            new { item.CategoryId, item.Amount, item.Currency, item.EffectiveFrom });
        await db.SaveChangesAsync(ct); await db.Database.CommitTransactionAsync(ct);
        return Results.Ok(new CategoryPriceResponse(item.Id, item.CategoryId, item.Amount, item.Currency, item.EffectiveFrom, item.CreatedAt));
    }

    private static async Task<IResult> ListFees(BillingDbContext db, TenantContext tenant, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Results.Forbid(); await BeginRead(db, tenant, ct);
        var result = await db.Fees.AsNoTracking().OrderByDescending(x => x.Period).ThenBy(x => x.EnrollmentId)
            .Select(x => new FeeResponse(x.Id, x.EnrollmentId, x.CategoryId, x.Period, x.DueDate, x.BaseAmount, x.Amount, x.Currency, x.Status, x.CreatedAt, x.SettledAt, x.SettlementOrigin)).ToListAsync(ct);
        await db.Database.CommitTransactionAsync(ct); return Results.Ok(result);
    }

    private static async Task<IResult> ListRuns(BillingDbContext db, TenantContext tenant, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Results.Forbid(); await BeginRead(db, tenant, ct);
        var result = await db.GenerationRuns.AsNoTracking().OrderByDescending(x => x.Period)
            .Select(x => new FeeGenerationRunResponse(x.Id, x.Period, x.Status, x.ScheduledAt, x.StartedAt, x.CompletedAt, x.GeneratedCount, x.ErrorCode)).ToListAsync(ct);
        await db.Database.CommitTransactionAsync(ct); return Results.Ok(result);
    }

    private static bool Valid(TenantContext tenant) => tenant.HasTenant && tenant.DisciplineId is not null;
    internal static async Task<bool> PrepareGlobalScope(Guid clubId, Guid disciplineId, AccessDbContext access, TenantContext tenant, CancellationToken ct)
    {
        tenant.SetDiscipline(clubId, disciplineId);
        await access.Database.BeginTransactionAsync(ct);
        await access.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
        var exists = await access.Clubs.IgnoreQueryFilters().AnyAsync(x => x.Id == clubId && x.IsActive, ct)
            && await access.Disciplines.AnyAsync(x => x.Id == disciplineId && x.ClubId == clubId && x.IsActive, ct);
        await access.Database.CommitTransactionAsync(ct);
        return exists;
    }
    private static async Task Begin(BillingDbContext db, TenantContext tenant, CancellationToken ct) { await db.Database.BeginTransactionAsync(ct); await Scope(db, tenant, ct); }
    private static async Task BeginRead(BillingDbContext db, TenantContext tenant, CancellationToken ct) { await db.Database.BeginTransactionAsync(ct); await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {tenant.ClubId.ToString()}, true)", ct); var discipline = tenant.DisciplineId?.ToString() ?? string.Empty; await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {discipline}, true)", ct); }
    private static async Task Scope(DbContext db, TenantContext tenant, CancellationToken ct) { await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {tenant.ClubId.ToString()}, true)", ct); await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {tenant.DisciplineId!.Value.ToString()}, true)", ct); }
    private static async Task<bool> Validate(IAntiforgery antiforgery, HttpContext context) { try { await antiforgery.ValidateRequestAsync(context); return true; } catch (AntiforgeryValidationException) { return false; } }
    private static BillingConfigurationResponse ToResponse(DisciplineBillingConfiguration x) => new(x.Id, x.ClubId, x.DisciplineId, x.GenerationDay, x.DueDay, x.TimeZoneId, x.Version, x.UpdatedAt);
    private static void Audit(BillingDbContext db, HttpContext context, TenantContext tenant, string action, string resourceType,
        Guid resourceId, object? previous, object values) => db.AuditEvents.Add(new BillingAuditEvent { AuditId = Guid.NewGuid(), OccurredAt = DateTimeOffset.UtcNow,
            ClubId = tenant.ClubId, DisciplineId = tenant.DisciplineId!.Value, ActorId = context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
            ActorType = context.User.FindFirstValue(ClaimTypes.Role)!, SessionId = context.User.FindFirstValue("session_id"), Action = action,
            ResourceType = resourceType, ResourceId = resourceId.ToString(), Result = "succeeded", PreviousValues = previous is null ? null : JsonSerializer.Serialize(previous),
            NewValues = JsonSerializer.Serialize(values), CorrelationId = context.TraceIdentifier, SchemaVersion = 1 });
}
