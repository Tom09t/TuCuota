using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Billing.Services;
using TuCuota.Modules.Sports.Persistence;

namespace TuCuota.Api.Billing;

/// <summary>Dependencias compartidas por las rutas de beneficios y mora (SPEC-003, R4.2).</summary>
public sealed record BenefitDependencies(BillingDbContext Db, SportsDbContext Sports, AccessDbContext Access, TenantContext Tenant,
    IAntiforgery Antiforgery, BillingClock Clock);

public static class BenefitEndpoints
{
    private const string GlobalPrefix = "/api/clubs/{clubId:guid}/disciplines/{disciplineId:guid}/billing";

    public static void MapBenefitEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/billing").RequireAuthorization("ClubAdministrator");
        var global = app.MapGroup(GlobalPrefix).RequireAuthorization("Superadministrator");

        group.MapGet("/fees/amount-due", ListAmountDue).WithName("ListFeeAmountsDue").Produces<List<FeeAmountDueResponse>>().Produces(403);
        global.MapGet("/fees/amount-due", (Guid clubId, Guid disciplineId, DateOnly? asOf, [AsParameters] BenefitDependencies d, CancellationToken ct) =>
            Global(clubId, disciplineId, d, () => ListAmountDue(asOf, d, ct), ct)).WithName("ListFeeAmountsDueAsSuperadministrator")
            .Produces<List<FeeAmountDueResponse>>().Produces(404);

        group.MapGet("/fees/{feeId:guid}/adjustments", ListAdjustments).WithName("ListFeeAdjustments").Produces<List<FeeAdjustmentResponse>>().Produces(403);
        global.MapGet("/fees/{feeId:guid}/adjustments", (Guid clubId, Guid disciplineId, Guid feeId, [AsParameters] BenefitDependencies d, CancellationToken ct) =>
            Global(clubId, disciplineId, d, () => ListAdjustments(feeId, d, ct), ct)).WithName("ListFeeAdjustmentsAsSuperadministrator")
            .Produces<List<FeeAdjustmentResponse>>().Produces(404);

        group.MapGet("/late-charge-policy", ListPolicies).WithName("ListLateChargePolicyVersions").Produces<List<LateChargePolicyResponse>>().Produces(403);
        global.MapGet("/late-charge-policy", (Guid clubId, Guid disciplineId, [AsParameters] BenefitDependencies d, CancellationToken ct) =>
            Global(clubId, disciplineId, d, () => ListPolicies(d, ct), ct)).WithName("ListLateChargePolicyVersionsAsSuperadministrator")
            .Produces<List<LateChargePolicyResponse>>().Produces(404);
        group.MapPut("/late-charge-policy", UpdatePolicy).RequireAuthorization("DisciplineAdministrator").WithName("UpdateLateChargePolicy")
            .Produces<LateChargePolicyResponse>().Produces(400).Produces(403).Produces(409);
        global.MapPut("/late-charge-policy", (Guid clubId, Guid disciplineId, UpdateLateChargePolicyRequest request, HttpContext context,
            [AsParameters] BenefitDependencies d, CancellationToken ct) => Global(clubId, disciplineId, d, () => UpdatePolicy(request, context, d, ct), ct))
            .WithName("UpdateLateChargePolicyAsSuperadministrator").Produces<LateChargePolicyResponse>().Produces(400).Produces(404).Produces(409);

        group.MapGet("/scholarship-types", ListScholarships).WithName("ListScholarshipTypes").Produces<List<ScholarshipTypeResponse>>().Produces(403);
        global.MapGet("/scholarship-types", (Guid clubId, Guid disciplineId, [AsParameters] BenefitDependencies d, CancellationToken ct) =>
            Global(clubId, disciplineId, d, () => ListScholarships(d, ct), ct)).WithName("ListScholarshipTypesAsSuperadministrator")
            .Produces<List<ScholarshipTypeResponse>>().Produces(404);
        group.MapPost("/scholarship-types", CreateScholarship).RequireAuthorization("DisciplineAdministrator").WithName("CreateScholarshipType")
            .Produces<ScholarshipTypeResponse>(201).Produces(400).Produces(403).Produces(409);
        global.MapPost("/scholarship-types", (Guid clubId, Guid disciplineId, CreateScholarshipTypeRequest request, HttpContext context,
            [AsParameters] BenefitDependencies d, CancellationToken ct) => Global(clubId, disciplineId, d, () => CreateScholarship(request, context, d, ct), ct))
            .WithName("CreateScholarshipTypeAsSuperadministrator").Produces<ScholarshipTypeResponse>(201).Produces(400).Produces(404).Produces(409);
        group.MapPut("/scholarship-types/{typeId:guid}/rules", ChangeScholarshipRules).RequireAuthorization("DisciplineAdministrator")
            .WithName("ChangeScholarshipRules").Produces<ScholarshipTypeResponse>().Produces(400).Produces(403).Produces(404).Produces(409);
        global.MapPut("/scholarship-types/{typeId:guid}/rules", (Guid clubId, Guid disciplineId, Guid typeId, ChangeScholarshipRulesRequest request,
            HttpContext context, [AsParameters] BenefitDependencies d, CancellationToken ct) =>
            Global(clubId, disciplineId, d, () => ChangeScholarshipRules(typeId, request, context, d, ct), ct))
            .WithName("ChangeScholarshipRulesAsSuperadministrator").Produces<ScholarshipTypeResponse>().Produces(400).Produces(404).Produces(409);
        group.MapPut("/scholarship-types/{typeId:guid}/status", ChangeScholarshipStatus).RequireAuthorization("DisciplineAdministrator")
            .WithName("ChangeScholarshipTypeStatus").Produces<ScholarshipTypeResponse>().Produces(400).Produces(403).Produces(404).Produces(409);
        global.MapPut("/scholarship-types/{typeId:guid}/status", (Guid clubId, Guid disciplineId, Guid typeId, ChangeScholarshipStatusRequest request,
            HttpContext context, [AsParameters] BenefitDependencies d, CancellationToken ct) =>
            Global(clubId, disciplineId, d, () => ChangeScholarshipStatus(typeId, request, context, d, ct), ct))
            .WithName("ChangeScholarshipTypeStatusAsSuperadministrator").Produces<ScholarshipTypeResponse>().Produces(400).Produces(404).Produces(409);

        group.MapGet("/benefits", ListBenefits).WithName("ListEnrollmentBenefits").Produces<List<BenefitResponse>>().Produces(403);
        global.MapGet("/benefits", (Guid clubId, Guid disciplineId, Guid? enrollmentId, [AsParameters] BenefitDependencies d, CancellationToken ct) =>
            Global(clubId, disciplineId, d, () => ListBenefits(enrollmentId, d, ct), ct)).WithName("ListEnrollmentBenefitsAsSuperadministrator")
            .Produces<List<BenefitResponse>>().Produces(404);
        group.MapPost("/benefits", AssignBenefit).RequireAuthorization("DisciplineAdministrator").WithName("AssignEnrollmentBenefit")
            .Produces<BenefitMutationResponse>(201).Produces(400).Produces(403).Produces(404).Produces<BenefitConflictResponse>(409);
        global.MapPost("/benefits", (Guid clubId, Guid disciplineId, AssignBenefitRequest request, HttpContext context,
            [AsParameters] BenefitDependencies d, CancellationToken ct) => Global(clubId, disciplineId, d, () => AssignBenefit(request, context, d, ct), ct))
            .WithName("AssignEnrollmentBenefitAsSuperadministrator").Produces<BenefitMutationResponse>(201).Produces(400).Produces(404).Produces<BenefitConflictResponse>(409);
        group.MapPost("/benefits/{benefitId:guid}/replace", ReplaceBenefit).RequireAuthorization("DisciplineAdministrator").WithName("ReplaceEnrollmentBenefit")
            .Produces<BenefitMutationResponse>().Produces(400).Produces(403).Produces(404).Produces<BenefitConflictResponse>(409).Produces<BenefitConflictResponse>(428);
        global.MapPost("/benefits/{benefitId:guid}/replace", (Guid clubId, Guid disciplineId, Guid benefitId, ReplaceBenefitRequest request, HttpContext context,
            [AsParameters] BenefitDependencies d, CancellationToken ct) => Global(clubId, disciplineId, d, () => ReplaceBenefit(benefitId, request, context, d, ct), ct))
            .WithName("ReplaceEnrollmentBenefitAsSuperadministrator").Produces<BenefitMutationResponse>().Produces(400).Produces(404)
            .Produces<BenefitConflictResponse>(409).Produces<BenefitConflictResponse>(428);
        group.MapPost("/benefits/{benefitId:guid}/end", EndBenefit).RequireAuthorization("DisciplineAdministrator").WithName("EndEnrollmentBenefit")
            .Produces<BenefitResponse>().Produces(400).Produces(403).Produces(404).Produces(409);
        global.MapPost("/benefits/{benefitId:guid}/end", (Guid clubId, Guid disciplineId, Guid benefitId, EndBenefitRequest request, HttpContext context,
            [AsParameters] BenefitDependencies d, CancellationToken ct) => Global(clubId, disciplineId, d, () => EndBenefit(benefitId, request, context, d, ct), ct))
            .WithName("EndEnrollmentBenefitAsSuperadministrator").Produces<BenefitResponse>().Produces(400).Produces(404).Produces(409);
    }

    private static async Task<IResult> ListAmountDue(DateOnly? asOf, [AsParameters] BenefitDependencies d, CancellationToken ct)
    {
        if (!d.Tenant.HasTenant) return Results.Forbid();
        var date = asOf ?? d.Clock.Today();
        await BeginRead(d, ct);
        var fees = await d.Db.Fees.AsNoTracking().OrderByDescending(x => x.Period).ThenBy(x => x.EnrollmentId).ToListAsync(ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(fees.Select(fee =>
        {
            var policy = LateChargePolicySnapshot.From(fee);
            var due = LateChargeCalculator.Calculate(fee.DueDate, fee.Amount, policy, date);
            return new FeeAmountDueResponse(fee.Id, fee.EnrollmentId, fee.CategoryId, fee.Period, fee.DueDate, fee.BaseAmount, fee.Amount, fee.Currency,
                fee.Status, fee.BenefitId, fee.BenefitKind, fee.BenefitValue, date, due.IsOverdue, due.InGracePeriod, due.DaysOverdue, due.LateCharge,
                due.TotalDue, ToResponse(policy), fee.Version);
        }).ToList());
    }

    private static async Task<IResult> ListAdjustments(Guid feeId, [AsParameters] BenefitDependencies d, CancellationToken ct)
    {
        if (!d.Tenant.HasTenant) return Results.Forbid();
        await BeginRead(d, ct);
        var items = await d.Db.FeeAdjustments.AsNoTracking().Where(x => x.FeeId == feeId).OrderBy(x => x.ChangedAt).ToListAsync(ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(items.Select(ToResponse).ToList());
    }

    private static async Task<IResult> ListPolicies([AsParameters] BenefitDependencies d, CancellationToken ct)
    {
        if (!d.Tenant.HasTenant) return Results.Forbid();
        await BeginRead(d, ct);
        var items = await d.Db.LateChargePolicies.AsNoTracking().OrderByDescending(x => x.Number).ToListAsync(ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(items.Select(ToResponse).ToList());
    }

    private static async Task<IResult> UpdatePolicy(UpdateLateChargePolicyRequest request, HttpContext context, [AsParameters] BenefitDependencies d, CancellationToken ct)
    {
        if (await Guard(context, d) is { } guard) return guard;
        await Begin(d, ct);
        var result = await new LateChargePolicyService(d.Db).ChangeAsync(d.Tenant.ClubId, d.Tenant.DisciplineId!.Value,
            new LateChargePolicyRequest(request.Enabled, request.GraceDays, request.Mode, request.FixedAmount, request.Percentage,
                request.Tiers?.Select(x => new LateChargeTier(x.FromDay, x.Percentage)).ToList(), request.ExpectedNumber), Actor(context), ct);
        if (result.Outcome != BenefitOutcome.Succeeded)
        {
            await d.Db.Database.RollbackTransactionAsync(ct);
            return result.Outcome == BenefitOutcome.StaleVersion ? Results.Conflict(new { code = "stale_version", currentNumber = result.CurrentNumber })
                : Results.ValidationProblem(new Dictionary<string, string[]> { ["policy"] = [result.Error!] });
        }
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(ToResponse(result.Policy!));
    }

    private static async Task<IResult> ListScholarships([AsParameters] BenefitDependencies d, CancellationToken ct)
    {
        if (!d.Tenant.HasTenant) return Results.Forbid();
        await BeginRead(d, ct);
        var types = await d.Db.ScholarshipTypes.AsNoTracking().OrderBy(x => x.Name).ToListAsync(ct);
        var rules = await d.Db.ScholarshipRules.AsNoTracking().OrderByDescending(x => x.Number).ToListAsync(ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(types.Select(type => ToResponse(type, rules.Where(x => x.ScholarshipTypeId == type.Id).ToList())).ToList());
    }

    private static async Task<IResult> CreateScholarship(CreateScholarshipTypeRequest request, HttpContext context, [AsParameters] BenefitDependencies d, CancellationToken ct)
    {
        if (await Guard(context, d) is { } guard) return guard;
        await Begin(d, ct);
        var result = await new BenefitService(d.Db).CreateScholarshipTypeAsync(d.Tenant.ClubId, d.Tenant.DisciplineId!.Value, request.Name, request.Kind,
            request.Value, Actor(context), ct);
        return await FinishScholarship(result, d, ct, created: true);
    }

    private static async Task<IResult> ChangeScholarshipRules(Guid typeId, ChangeScholarshipRulesRequest request, HttpContext context,
        [AsParameters] BenefitDependencies d, CancellationToken ct)
    {
        if (await Guard(context, d) is { } guard) return guard;
        await Begin(d, ct);
        var result = await new BenefitService(d.Db).ChangeScholarshipRulesAsync(typeId, request.Kind, request.Value, request.Scope, request.ExpectedVersion, Actor(context), ct);
        return await FinishScholarship(result, d, ct);
    }

    private static async Task<IResult> ChangeScholarshipStatus(Guid typeId, ChangeScholarshipStatusRequest request, HttpContext context,
        [AsParameters] BenefitDependencies d, CancellationToken ct)
    {
        if (await Guard(context, d) is { } guard) return guard;
        await Begin(d, ct);
        var result = await new BenefitService(d.Db).SetScholarshipTypeStatusAsync(typeId, request.IsActive, request.ExpectedVersion, d.Clock.Today(), Actor(context), ct);
        return await FinishScholarship(result, d, ct);
    }

    private static async Task<IResult> ListBenefits(Guid? enrollmentId, [AsParameters] BenefitDependencies d, CancellationToken ct)
    {
        if (!d.Tenant.HasTenant) return Results.Forbid();
        await BeginRead(d, ct);
        var query = d.Db.Benefits.AsNoTracking();
        if (enrollmentId is { } id) query = query.Where(x => x.EnrollmentId == id);
        var items = await query.OrderBy(x => x.EnrollmentId).ThenBy(x => x.StartPeriod).ThenBy(x => x.CreatedAt).ToListAsync(ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(items.Select(ToResponse).ToList());
    }

    private static async Task<IResult> AssignBenefit(AssignBenefitRequest request, HttpContext context, [AsParameters] BenefitDependencies d, CancellationToken ct)
    {
        if (await Guard(context, d) is { } guard) return guard;
        if (!await EnrollmentIsEnabled(request.EnrollmentId, d, ct)) return Results.NotFound();
        await Begin(d, ct);
        var result = await new BenefitService(d.Db).AssignAsync(d.Tenant.ClubId, d.Tenant.DisciplineId!.Value, ToRequest(request), d.Clock.Today(), Actor(context), ct);
        return await FinishBenefit(result, d, ct, created: true);
    }

    private static async Task<IResult> ReplaceBenefit(Guid benefitId, ReplaceBenefitRequest request, HttpContext context, [AsParameters] BenefitDependencies d, CancellationToken ct)
    {
        if (await Guard(context, d) is { } guard) return guard;
        if (!await EnrollmentIsEnabled(request.Replacement.EnrollmentId, d, ct)) return Results.NotFound();
        await Begin(d, ct);
        var result = await new BenefitService(d.Db).ReplaceAsync(d.Tenant.ClubId, d.Tenant.DisciplineId!.Value, benefitId, ToRequest(request.Replacement),
            request.Confirmed, request.ExpectedVersion, d.Clock.Today(), Actor(context), ct);
        return await FinishBenefit(result, d, ct);
    }

    private static async Task<IResult> EndBenefit(Guid benefitId, EndBenefitRequest request, HttpContext context, [AsParameters] BenefitDependencies d, CancellationToken ct)
    {
        if (await Guard(context, d) is { } guard) return guard;
        await Begin(d, ct);
        var result = await new BenefitService(d.Db).EndAsync(benefitId, request.EndPeriod, request.ExpectedVersion, d.Clock.Today(), Actor(context), ct);
        if (result.Outcome != BenefitOutcome.Succeeded) return await Fail(result, d, ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(ToResponse(result.Benefit!));
    }

    private static async Task<IResult> FinishBenefit(BenefitResult result, BenefitDependencies d, CancellationToken ct, bool created = false)
    {
        if (result.Outcome != BenefitOutcome.Succeeded) return await Fail(result, d, ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        var body = new BenefitMutationResponse(ToResponse(result.Benefit!), result.Conflicting is null ? null : ToResponse(result.Conflicting),
            result.Adjustment is null ? null : ToResponse(result.Adjustment));
        return created ? Results.Created($"/api/billing/benefits/{result.Benefit!.Id}", body) : Results.Ok(body);
    }

    private static async Task<IResult> Fail(BenefitResult result, BenefitDependencies d, CancellationToken ct)
    {
        await d.Db.Database.RollbackTransactionAsync(ct);
        var conflicting = result.Conflicting is null ? null : ToResponse(result.Conflicting);
        return result.Outcome switch
        {
            BenefitOutcome.NotFound => Results.NotFound(),
            BenefitOutcome.Invalid => Results.ValidationProblem(new Dictionary<string, string[]> { ["benefit"] = [result.Error!] }),
            BenefitOutcome.Overlap => Results.Conflict(new BenefitConflictResponse("benefit_overlap", result.Error!, conflicting, null)),
            BenefitOutcome.NotReplaceable => Results.Conflict(new BenefitConflictResponse("benefit_not_replaceable", result.Error!, conflicting, null)),
            BenefitOutcome.StaleVersion => Results.Conflict(new BenefitConflictResponse("stale_version", "La versión cambió.", null, result.CurrentVersion)),
            BenefitOutcome.ConfirmationRequired => Results.Json(new BenefitConflictResponse("confirmation_required", result.Error!, conflicting, null), statusCode: 428),
            _ => Results.Conflict(new BenefitConflictResponse("conflict", result.Error ?? "Conflicto.", conflicting, null)),
        };
    }

    private static async Task<IResult> FinishScholarship(ScholarshipResult result, BenefitDependencies d, CancellationToken ct, bool created = false)
    {
        if (result.Outcome != BenefitOutcome.Succeeded)
        {
            await d.Db.Database.RollbackTransactionAsync(ct);
            return result.Outcome switch
            {
                BenefitOutcome.NotFound => Results.NotFound(),
                BenefitOutcome.Invalid => Results.ValidationProblem(new Dictionary<string, string[]> { ["scholarship"] = [result.Error!] }),
                BenefitOutcome.StaleVersion => Results.Conflict(new { code = "stale_version", currentVersion = result.CurrentVersion }),
                BenefitOutcome.InUse => Results.Conflict(new { code = "scholarship_in_use", message = result.Error }),
                _ => Results.Conflict(new { code = "scholarship_conflict", message = result.Error }),
            };
        }
        var rules = await d.Db.ScholarshipRules.AsNoTracking().Where(x => x.ScholarshipTypeId == result.Type!.Id).OrderByDescending(x => x.Number).ToListAsync(ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        var body = ToResponse(result.Type!, rules);
        return created ? Results.Created($"/api/billing/scholarship-types/{body.Id}", body) : Results.Ok(body);
    }

    private static async Task<IResult> Global(Guid clubId, Guid disciplineId, BenefitDependencies d, Func<Task<IResult>> handler, CancellationToken ct) =>
        await BillingEndpoints.PrepareGlobalScope(clubId, disciplineId, d.Access, d.Tenant, ct) ? await handler() : Results.NotFound();

    private static async Task<IResult?> Guard(HttpContext context, BenefitDependencies d)
    {
        if (!d.Tenant.HasTenant || d.Tenant.DisciplineId is null) return Results.Forbid();
        try { await d.Antiforgery.ValidateRequestAsync(context); return null; }
        catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    }

    private static async Task<bool> EnrollmentIsEnabled(Guid enrollmentId, BenefitDependencies d, CancellationToken ct)
    {
        await d.Sports.Database.BeginTransactionAsync(ct);
        await SetScope(d.Sports, d.Tenant, ct);
        var exists = await d.Sports.Enrollments.AsNoTracking().AnyAsync(x => x.Id == enrollmentId && x.IsActive, ct);
        await d.Sports.Database.CommitTransactionAsync(ct);
        return exists;
    }

    private static BillingActor Actor(HttpContext context) => new(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        context.User.FindFirstValue(ClaimTypes.Role)!, context.User.FindFirstValue("session_id"), context.TraceIdentifier);

    private static BenefitRequest ToRequest(AssignBenefitRequest x) => new(x.EnrollmentId, x.Kind, x.Value, x.ScholarshipTypeId, x.StartPeriod, x.EndPeriod);

    private static async Task Begin(BenefitDependencies d, CancellationToken ct) { await d.Db.Database.BeginTransactionAsync(ct); await SetScope(d.Db, d.Tenant, ct); }

    private static async Task BeginRead(BenefitDependencies d, CancellationToken ct)
    {
        await d.Db.Database.BeginTransactionAsync(ct);
        await d.Db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {d.Tenant.ClubId.ToString()}, true)", ct);
        var discipline = d.Tenant.DisciplineId?.ToString() ?? string.Empty;
        await d.Db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {discipline}, true)", ct);
    }

    private static async Task SetScope(DbContext db, TenantContext tenant, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {tenant.ClubId.ToString()}, true)", ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {tenant.DisciplineId!.Value.ToString()}, true)", ct);
    }

    private static LateChargePolicySnapshotResponse ToResponse(LateChargePolicySnapshot x) => new(x.Enabled, x.GraceDays, x.Mode, x.FixedAmount, x.Percentage,
        x.Tiers.Select(t => new LateChargeTierDto(t.FromDay, t.Percentage)).ToList());
    private static LateChargePolicyResponse ToResponse(LateChargePolicyVersion x) => new(x.Id, x.Number, x.Enabled, x.GraceDays, x.Mode, x.FixedAmount, x.Percentage,
        LateChargeTiersJson.Parse(x.Tiers).Select(t => new LateChargeTierDto(t.FromDay, t.Percentage)).ToList(), x.CreatedAt);
    private static ScholarshipRuleResponse ToResponse(ScholarshipRuleVersion x) => new(x.Id, x.Number, x.Kind, x.Value, x.ChangeScope, x.CreatedAt);
    private static ScholarshipTypeResponse ToResponse(ScholarshipType type, List<ScholarshipRuleVersion> rules) => new(type.Id, type.Name, type.IsActive, type.Version,
        ToResponse(rules.Single(x => x.Id == type.CurrentRuleVersionId)), rules.Select(ToResponse).ToList());
    private static BenefitResponse ToResponse(EnrollmentBenefit x) => new(x.Id, x.EnrollmentId, x.Kind, x.Value, x.ScholarshipTypeId, x.ScholarshipRuleVersionId,
        x.StartPeriod, x.EndPeriod, x.Status, x.ReplacesBenefitId, x.ReplacedByBenefitId, x.CreatedBy, x.CreatedAt, x.Version);
    private static FeeAdjustmentResponse ToResponse(FeeAmountAdjustment x) => new(x.Id, x.FeeId, x.PreviousBenefitId, x.BenefitId, x.PreviousAmount, x.NewAmount,
        x.PreviousLateCharge, x.NewLateCharge, x.Reason, x.ChangedBy, x.ChangedAt);
}
