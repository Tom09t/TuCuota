using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using TuCuota.Api.Contracts;
using TuCuota.Modules.Commercial.Domain;
using TuCuota.Modules.Commercial.Services;

namespace TuCuota.Api.Commercial;

/// <summary>Liquidaciones, cierres y suspensión comercial (SPEC-005/006, R4.3b).</summary>
public static class SettlementEndpoints
{
    public static void MapSettlementEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/clubs/{clubId:guid}/commercial").RequireAuthorization("Superadministrator");
        group.MapGet("/settlements", ListAll).WithName("ListCommercialSettlements").Produces<List<SettlementResponse>>().Produces(404);
        group.MapPost("/settlements/{settlementId:guid}/decision", Decide).WithName("DecideCommercialSettlement")
            .Produces<SettlementResponse>().Produces(400).Produces(404).Produces(409);
        group.MapPost("/settlements/{settlementId:guid}/external-payment", RecordPayment).WithName("RecordCommercialSettlementExternalPayment")
            .Produces<SettlementResponse>().Produces(400).Produces(404).Produces(409);
        group.MapGet("/contracts/{contractId:guid}/closures", ListClosures).WithName("ListCommercialMonthlyClosures").Produces<List<MonthlyClosureResponse>>().Produces(404);
        group.MapGet("/contracts/{contractId:guid}/suspensions", ListSuspensions).WithName("ListCommercialSuspensions").Produces<List<SuspensionResponse>>().Produces(404);
        group.MapPost("/contracts/{contractId:guid}/suspension", Suspend).WithName("SuspendCommercialResponsible")
            .Produces<SuspensionResponse>().Produces(400).Produces(404).Produces(409);
        group.MapPost("/contracts/{contractId:guid}/reactivation", Reactivate).WithName("ReactivateCommercialResponsible")
            .Produces<SuspensionResponse>().Produces(400).Produces(404).Produces(409);
        app.MapGet("/api/commercial/settlements", ListOwn).RequireAuthorization("ClubAdministrator").WithName("ListOwnCommercialSettlements")
            .Produces<List<SettlementResponse>>().Produces(403);
    }

    private static async Task<IResult> ListAll(Guid clubId, [AsParameters] CommercialDependencies d, CancellationToken ct)
    {
        if (!await CommercialScope.BeginAsync(clubId, d, ct)) return Results.NotFound();
        var items = await d.Db.Settlements.AsNoTracking().OrderByDescending(x => x.Month).ToListAsync(ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(items.Select(ToResponse).ToList());
    }

    /// <summary>Cada responsable consulta sólo sus liquidaciones: el delegado las del club; el administrador las de su disciplina independiente.</summary>
    private static async Task<IResult> ListOwn([AsParameters] CommercialDependencies d, CancellationToken ct)
    {
        if (!d.Tenant.HasTenant) return Results.Forbid();
        await d.Db.Database.BeginTransactionAsync(ct);
        await d.Db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {d.Tenant.ClubId.ToString()}, true)", ct);
        var disciplineId = d.Tenant.DisciplineId;
        var items = await d.Db.Settlements.AsNoTracking().Where(x => x.DisciplineId == disciplineId).OrderByDescending(x => x.Month).ToListAsync(ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(items.Select(ToResponse).ToList());
    }

    private static async Task<IResult> Decide(Guid clubId, Guid settlementId, DecideSettlementRequest request, HttpContext context,
        [AsParameters] CommercialDependencies d, CancellationToken ct)
    {
        if (await CommercialScope.GuardAsync(context, d) is { } guard) return guard;
        if (!await CommercialScope.BeginAsync(clubId, d, ct)) return Results.NotFound();
        var result = await new SettlementService(d.Db).DecideAsync(settlementId, request.Decision, request.FinalAmount, request.Justification,
            request.ExpectedVersion, d.Clock.Today(), CommercialScope.Actor(context), ct);
        return await CommercialScope.FinishAsync(result, ToResponse, d, ct);
    }

    private static async Task<IResult> RecordPayment(Guid clubId, Guid settlementId, RecordSettlementPaymentRequest request, HttpContext context,
        [AsParameters] CommercialDependencies d, CancellationToken ct)
    {
        if (await CommercialScope.GuardAsync(context, d) is { } guard) return guard;
        if (!await CommercialScope.BeginAsync(clubId, d, ct)) return Results.NotFound();
        var result = await new SettlementService(d.Db).RecordExternalPaymentAsync(settlementId, request.Method, request.PaidOn, request.ExpectedVersion,
            d.Clock.Today(), CommercialScope.Actor(context), ct);
        return await CommercialScope.FinishAsync(result, ToResponse, d, ct);
    }

    private static async Task<IResult> ListClosures(Guid clubId, Guid contractId, [AsParameters] CommercialDependencies d, CancellationToken ct)
    {
        if (!await CommercialScope.BeginAsync(clubId, d, ct)) return Results.NotFound();
        var items = await d.Db.Closures.AsNoTracking().Where(x => x.ContractId == contractId).OrderByDescending(x => x.Month).ToListAsync(ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(items.Select(x => new MonthlyClosureResponse(x.Id, x.ContractId, x.ContractVersionId, x.Month, x.CountedPayments, x.TotalPaidFees,
            x.MinimumPercentage, x.MinimumPayments, x.MissingPayments, x.AverageFeeAmount, x.PenaltyRate, x.GraceExempt, x.Charge, x.SettlementId, x.ClosedAt)).ToList());
    }

    private static async Task<IResult> ListSuspensions(Guid clubId, Guid contractId, [AsParameters] CommercialDependencies d, CancellationToken ct)
    {
        if (!await CommercialScope.BeginAsync(clubId, d, ct)) return Results.NotFound();
        var items = await d.Db.Suspensions.AsNoTracking().Where(x => x.ContractId == contractId).OrderByDescending(x => x.CreatedAt).ToListAsync(ct);
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(items.Select(ToResponse).ToList());
    }

    private static async Task<IResult> Suspend(Guid clubId, Guid contractId, SuspendResponsibleRequest request, HttpContext context,
        [AsParameters] CommercialDependencies d, CancellationToken ct)
    {
        if (await CommercialScope.GuardAsync(context, d) is { } guard) return guard;
        if (!await CommercialScope.BeginAsync(clubId, d, ct)) return Results.NotFound();
        var result = await new SettlementService(d.Db).SuspendAsync(contractId, request.Reason, d.Clock.Today(), CommercialScope.Actor(context), ct);
        return await CommercialScope.FinishAsync(result, ToResponse, d, ct);
    }

    private static async Task<IResult> Reactivate(Guid clubId, Guid contractId, ReactivateResponsibleRequest request, HttpContext context,
        [AsParameters] CommercialDependencies d, CancellationToken ct)
    {
        if (await CommercialScope.GuardAsync(context, d) is { } guard) return guard;
        if (!await CommercialScope.BeginAsync(clubId, d, ct)) return Results.NotFound();
        var result = await new SettlementService(d.Db).ReactivateAsync(contractId, request.EnableRegularization, d.Clock.Today(), CommercialScope.Actor(context), ct);
        return await CommercialScope.FinishAsync(result, ToResponse, d, ct);
    }

    private static SettlementResponse ToResponse(Settlement x) => new(x.Id, x.ContractId, x.DisciplineId, x.Month, x.ResponsibleName, x.OriginalAmount,
        x.FinalAmount, x.Status, x.Decision, x.Justification, x.DecidedBy, x.DecidedAt, x.DueDate, x.PaymentMethod, x.PaidOn, x.PaymentRecordedBy, x.Version);

    private static SuspensionResponse ToResponse(CommercialSuspension x) => new(x.Id, x.ContractId, x.DisciplineId, x.SuspendedOn, x.Reason, x.SuspendedBy,
        x.ReactivatedOn, x.ReactivatedBy, x.RegularizationEnabled, SettlementService.RegularizableMonths(x));
}

internal static class CommercialScope
{
    public static async Task<bool> BeginAsync(Guid clubId, CommercialDependencies d, CancellationToken ct)
    {
        if (!await d.Access.Clubs.IgnoreQueryFilters().AnyAsync(x => x.Id == clubId, ct)) return false;
        d.Tenant.SetClub(clubId);
        await d.Db.Database.BeginTransactionAsync(ct);
        await d.Db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {clubId.ToString()}, true)", ct);
        return true;
    }

    public static async Task<IResult?> GuardAsync(HttpContext context, CommercialDependencies d)
    {
        try { await d.Antiforgery.ValidateRequestAsync(context); return null; }
        catch (Microsoft.AspNetCore.Antiforgery.AntiforgeryValidationException) { return Results.BadRequest(new { code = "invalid_antiforgery_token" }); }
    }

    public static CommercialActor Actor(HttpContext context) => new(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!,
        context.User.FindFirstValue(ClaimTypes.Role)!, context.User.FindFirstValue("session_id"), context.TraceIdentifier);

    public static async Task<IResult> FinishAsync<T, TResponse>(CommercialResult<T> result, Func<T, TResponse> map, CommercialDependencies d, CancellationToken ct)
    {
        if (result.Outcome != CommercialOutcome.Succeeded)
        {
            await d.Db.Database.RollbackTransactionAsync(ct);
            return result.Outcome switch
            {
                CommercialOutcome.NotFound => Results.NotFound(),
                CommercialOutcome.Invalid => Results.ValidationProblem(new Dictionary<string, string[]> { ["commercial"] = [result.Error!] }),
                CommercialOutcome.StaleVersion => Results.Conflict(new { code = "stale_version", currentVersion = result.CurrentVersion }),
                CommercialOutcome.NotAllowed => Results.Conflict(new { code = "operation_not_allowed", message = result.Error }),
                _ => Results.Conflict(new { code = "commercial_conflict", message = result.Error }),
            };
        }
        await d.Db.Database.CommitTransactionAsync(ct);
        return Results.Ok(map(result.Value!));
    }
}
