using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Access.Persistence;
using TuCuota.Modules.Billing.Services;
using TuCuota.Modules.Commercial.Domain;
using TuCuota.Modules.Commercial.Persistence;
using TuCuota.Modules.Commercial.Services;

namespace TuCuota.Api.Commercial;

public sealed record CommercialDependencies(CommercialDbContext Db, AccessDbContext Access, TenantContext Tenant, IAntiforgery Antiforgery, BillingClock Clock);

/// <summary>Contratos comerciales (SPEC-006/007, R4.3). Sólo el superadministrador opera.</summary>
public static class CommercialEndpoints
{
    public static void MapCommercialEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/clubs/{clubId:guid}/commercial").RequireAuthorization("Superadministrator");
        group.MapGet("/contracts", List).WithName("ListCommercialContracts").Produces<List<CommercialContractResponse>>().Produces(404);
        group.MapPost("/contracts", Create).WithName("CreateCommercialContract").Produces<CommercialContractResponse>(201).Produces(400).Produces(404).Produces(409);
        group.MapPut("/contracts/{contractId:guid}/conditions", ChangeConditions).WithName("ChangeCommercialContractConditions")
            .Produces<CommercialContractResponse>().Produces(400).Produces(404).Produces(409);
        group.MapPut("/contracts/{contractId:guid}/grace", ChangeGrace).WithName("ChangeCommercialContractGrace")
            .Produces<CommercialContractResponse>().Produces(400).Produces(404).Produces(409);
        group.MapPut("/contracts/{contractId:guid}/continuity", AuthorizeContinuity).WithName("AuthorizeCommercialContractContinuity")
            .Produces<CommercialContractResponse>().Produces(400).Produces(404).Produces(409);
        group.MapPost("/contracts/{contractId:guid}/renewals", StartRenewal).WithName("StartCommercialContractRenewal")
            .Produces<CommercialContractResponse>(201).Produces(400).Produces(404).Produces(409);
        group.MapPut("/contracts/{contractId:guid}/versions/{versionId:guid}", EditVersion).WithName("EditCommercialContractVersion")
            .Produces<CommercialContractResponse>().Produces(400).Produces(404).Produces(409);
        group.MapPost("/contracts/{contractId:guid}/versions/{versionId:guid}/confirm", ConfirmVersion).WithName("ConfirmCommercialContractVersion")
            .Produces<CommercialContractResponse>().Produces(400).Produces(404).Produces(409);
        group.MapPost("/contracts/{contractId:guid}/versions/{versionId:guid}/cancel", CancelVersion).WithName("CancelCommercialContractVersion")
            .Produces<CommercialContractResponse>().Produces(400).Produces(404).Produces(409);
        group.MapGet("/contracts/{contractId:guid}/changes", ListChanges).WithName("ListCommercialContractChanges").Produces<List<ContractChangeResponse>>().Produces(404);
        group.MapGet("/alerts", ListAlerts).WithName("ListCommercialAlerts").Produces<List<CommercialAlertResponse>>().Produces(404);
    }

    private static async Task<IResult> List(Guid clubId, [AsParameters] CommercialDependencies d, CancellationToken ct)
    {
        if (!await Begin(clubId, d, ct)) return Results.NotFound();
        var contracts = await d.Db.Contracts.AsNoTracking().OrderBy(x => x.DisciplineId).ToListAsync(ct);
        var result = new List<CommercialContractResponse>();
        foreach (var contract in contracts) result.Add(await ToResponse(contract, d, ct));
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> Create(Guid clubId, CreateCommercialContractRequest request, HttpContext context, [AsParameters] CommercialDependencies d, CancellationToken ct)
    {
        if (await Guard(context, d) is { } guard) return guard;
        if (request.DisciplineId is { } disciplineId && !await DisciplineBelongs(clubId, disciplineId, d, ct)) return Results.NotFound();
        if (!await Begin(clubId, d, ct)) return Results.NotFound();
        var result = await new ContractService(d.Db).CreateAsync(clubId, request.DisciplineId, request.ResponsibleName, request.StartMonth, request.EndDate,
            ToConditions(request.Conditions), request.GraceEndMonth, Actor(context), ct);
        return await Finish(result, result.Value, d, ct, created: true);
    }

    private static async Task<IResult> ChangeConditions(Guid clubId, Guid contractId, ChangeContractConditionsRequest request, HttpContext context,
        [AsParameters] CommercialDependencies d, CancellationToken ct) => await Mutate(clubId, contractId, context, d, async service =>
        { var r = await service.ChangeConditionsAsync(contractId, ToConditions(request.Conditions), request.ExpectedVersion, d.Clock.Today(), Actor(context), ct); return (r.Outcome, r.Error, r.CurrentVersion); }, ct);

    private static async Task<IResult> ChangeGrace(Guid clubId, Guid contractId, ChangeContractGraceRequest request, HttpContext context,
        [AsParameters] CommercialDependencies d, CancellationToken ct) => await Mutate(clubId, contractId, context, d, async service =>
        { var r = await service.ChangeGraceAsync(contractId, request.GraceEndMonth, request.ExpectedVersion, d.Clock.Today(), Actor(context), ct); return (r.Outcome, r.Error, r.CurrentVersion); }, ct);

    private static async Task<IResult> AuthorizeContinuity(Guid clubId, Guid contractId, AuthorizeContinuityRequest request, HttpContext context,
        [AsParameters] CommercialDependencies d, CancellationToken ct) => await Mutate(clubId, contractId, context, d, async service =>
        { var r = await service.AuthorizeContinuityAsync(contractId, request.Until, request.ExpectedVersion, d.Clock.Today(), Actor(context), ct); return (r.Outcome, r.Error, r.CurrentVersion); }, ct);

    private static async Task<IResult> StartRenewal(Guid clubId, Guid contractId, HttpContext context, [AsParameters] CommercialDependencies d, CancellationToken ct) =>
        await Mutate(clubId, contractId, context, d, async service =>
        { var r = await service.StartRenewalAsync(contractId, d.Clock.Today(), Actor(context), ct); return (r.Outcome, r.Error, r.CurrentVersion); }, true, ct);

    private static async Task<IResult> EditVersion(Guid clubId, Guid contractId, Guid versionId, EditContractVersionRequest request, HttpContext context,
        [AsParameters] CommercialDependencies d, CancellationToken ct) => await MutateVersion(clubId, contractId, versionId, context, d, async service =>
        { var r = await service.EditRenewalAsync(versionId, request.StartMonth, request.EndDate, ToConditions(request.Conditions), request.ExpectedVersion, d.Clock.Today(), Actor(context), ct); return (r.Outcome, r.Error, r.CurrentVersion); }, ct);

    private static async Task<IResult> ConfirmVersion(Guid clubId, Guid contractId, Guid versionId, ConfirmContractVersionRequest request, HttpContext context,
        [AsParameters] CommercialDependencies d, CancellationToken ct) => await MutateVersion(clubId, contractId, versionId, context, d, async service =>
        { var r = await service.ConfirmRenewalAsync(versionId, request.ExpectedVersion, d.Clock.Today(), Actor(context), ct); return (r.Outcome, r.Error, r.CurrentVersion); }, ct);

    private static async Task<IResult> CancelVersion(Guid clubId, Guid contractId, Guid versionId, CancelContractVersionRequest request, HttpContext context,
        [AsParameters] CommercialDependencies d, CancellationToken ct) => await MutateVersion(clubId, contractId, versionId, context, d, async service =>
        { var r = await service.CancelRenewalAsync(versionId, request.Reason, request.ExpectedVersion, d.Clock.Today(), Actor(context), ct); return (r.Outcome, r.Error, r.CurrentVersion); }, ct);

    private static async Task<IResult> ListChanges(Guid clubId, Guid contractId, [AsParameters] CommercialDependencies d, CancellationToken ct)
    {
        if (!await Begin(clubId, d, ct)) return Results.NotFound();
        var items = await d.Db.Changes.AsNoTracking().Where(x => x.ContractId == contractId).OrderBy(x => x.ChangedAt).ToListAsync(ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(items.Select(x => new ContractChangeResponse(x.Id, x.ContractVersionId, x.Kind, x.PreviousValues, x.NewValues, x.Reason, x.ChangedBy, x.ChangedAt)).ToList());
    }

    private static async Task<IResult> ListAlerts(Guid clubId, [AsParameters] CommercialDependencies d, CancellationToken ct)
    {
        if (!await Begin(clubId, d, ct)) return Results.NotFound();
        var items = await d.Db.Alerts.AsNoTracking().Where(x => x.ResolvedAt == null).OrderBy(x => x.TargetDate).ThenBy(x => x.ThresholdDays).ToListAsync(ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(items.Select(x => new CommercialAlertResponse(x.Id, x.ClubId, x.DisciplineId, x.ContractId, x.Kind, x.TargetDate, x.ThresholdDays,
            x.ResponsibleName, x.CreatedAt)).ToList());
    }

    private static Task<IResult> MutateVersion(Guid clubId, Guid contractId, Guid versionId, HttpContext context, CommercialDependencies d,
        Func<ContractService, Task<(CommercialOutcome, string?, long?)>> action, CancellationToken ct) =>
        Mutate(clubId, contractId, context, d, async service =>
            await d.Db.Versions.AnyAsync(x => x.Id == versionId && x.ContractId == contractId, ct) ? await action(service) : (CommercialOutcome.NotFound, null, null), ct);

    private static async Task<IResult> Mutate(Guid clubId, Guid contractId, HttpContext context, CommercialDependencies d,
        Func<ContractService, Task<(CommercialOutcome Outcome, string? Error, long? CurrentVersion)>> action, CancellationToken ct)
        => await Mutate(clubId, contractId, context, d, action, false, ct);

    private static async Task<IResult> Mutate(Guid clubId, Guid contractId, HttpContext context, CommercialDependencies d,
        Func<ContractService, Task<(CommercialOutcome Outcome, string? Error, long? CurrentVersion)>> action, bool created, CancellationToken ct)
    {
        if (await Guard(context, d) is { } guard) return guard;
        if (!await Begin(clubId, d, ct)) return Results.NotFound();
        var (outcome, error, currentVersion) = await action(new ContractService(d.Db));
        var contract = outcome == CommercialOutcome.Succeeded ? await d.Db.Contracts.SingleAsync(x => x.Id == contractId, ct) : null;
        return await Finish(new CommercialResult<CommercialContract>(outcome, contract, error, currentVersion), contract, d, ct, created);
    }

    private static async Task<IResult> Finish<T>(CommercialResult<T> result, CommercialContract? contract, CommercialDependencies d, CancellationToken ct, bool created = false)
    {
        if (result.Outcome != CommercialOutcome.Succeeded)
        {
            await d.Db.Database.RollbackTransactionAsync(ct);
            return result.Outcome switch
            {
                CommercialOutcome.NotFound => Results.NotFound(),
                CommercialOutcome.Invalid => Results.ValidationProblem(new Dictionary<string, string[]> { ["contract"] = [result.Error!] }),
                CommercialOutcome.StaleVersion => Results.Conflict(new { code = "stale_version", currentVersion = result.CurrentVersion }),
                CommercialOutcome.NotAllowed => Results.Conflict(new { code = "operation_not_allowed", message = result.Error }),
                _ => Results.Conflict(new { code = "contract_conflict", message = result.Error }),
            };
        }
        var body = await ToResponse(contract!, d, ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        return created ? Results.Created($"/api/clubs/{body.ClubId}/commercial/contracts/{body.Id}", body) : Results.Ok(body);
    }

    private static async Task<CommercialContractResponse> ToResponse(CommercialContract contract, CommercialDependencies d, CancellationToken ct)
    {
        var service = new ContractService(d.Db); var today = d.Clock.Today();
        var versions = await d.Db.Versions.AsNoTracking().Where(x => x.ContractId == contract.Id).OrderBy(x => x.Number).ToListAsync(ct);
        var current = await service.VersionForMonthAsync(contract.Id, today, ct);
        return new CommercialContractResponse(contract.Id, contract.ClubId, contract.DisciplineId, contract.ResponsibleName, contract.GraceEndMonth,
            contract.ContinuityUntil, await service.ExpiryDateAsync(contract, today, ct), current?.Id, contract.Version,
            versions.Select(x => new ContractVersionResponse(x.Id, x.Number, x.Status, x.StartMonth, x.EndDate, x.MinimumPayments, x.PenaltyMode, x.PenaltyAmount,
                x.CopiedFromVersionId, x.CancellationReason, x.ConfirmedBy, x.ConfirmedAt, x.CancelledBy, x.CancelledAt, x.Version)).ToList());
    }

    private static async Task<bool> Begin(Guid clubId, CommercialDependencies d, CancellationToken ct)
    {
        var exists = await d.Access.Clubs.IgnoreQueryFilters().AnyAsync(x => x.Id == clubId, ct);
        if (!exists) return false;
        d.Tenant.SetClub(clubId);
        await d.Db.Database.BeginTransactionAsync(ct);
        await d.Db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
        return true;
    }

    private static async Task<bool> DisciplineBelongs(Guid clubId, Guid disciplineId, CommercialDependencies d, CancellationToken ct)
    {
        await d.Access.Database.BeginTransactionAsync(ct);
        await d.Access.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
        var exists = await d.Access.Disciplines.IgnoreQueryFilters().AnyAsync(x => x.Id == disciplineId && x.ClubId == clubId, ct);
        await d.Access.Database.CommitTransactionAsync(ct);
        return exists;
    }

    private static async Task<IResult?> Guard(HttpContext context, CommercialDependencies d)
    {
        try { await d.Antiforgery.ValidateRequestAsync(context); return null; }
        catch (AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    }

    private static ContractConditions ToConditions(ContractConditionsDto x) => new(x.MinimumPayments, x.PenaltyMode, x.PenaltyAmount);

    private static CommercialActor Actor(HttpContext context) => new(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        context.User.FindFirstValue(ClaimTypes.Role)!, context.User.FindFirstValue("session_id"), context.TraceIdentifier);
}
