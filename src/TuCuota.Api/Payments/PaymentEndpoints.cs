using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;
using TuCuota.Api.Contracts;
using TuCuota.BuildingBlocks.Tenancy;
using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Persistence;
using TuCuota.Modules.Billing.Services;
using TuCuota.Modules.Payments.Domain;
using TuCuota.Modules.Payments.Persistence;

namespace TuCuota.Api.Payments;

/// <summary>R5.1 — Registro auditado e idempotente de pagos externos (SPEC-004, ADR-0010, ADR-0011).</summary>
public static class PaymentEndpoints
{
    public const string IdempotencyHeader = "Idempotency-Key";
    private const int MaxFeesPerPayment = 60;
    private static readonly TimeZoneInfo ArgentinaTimeZone = TimeZoneInfo.FindSystemTimeZoneById("America/Argentina/Buenos_Aires");

    public static void MapPaymentEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/payments").RequireAuthorization("ClubAdministrator");
        group.MapGet("/", ListPayments).WithName("ListPayments").Produces<List<PaymentResponse>>().Produces(403);
        group.MapPost("/external", RegisterExternalPayment).RequireAuthorization("DisciplineAdministrator")
            .WithName("RegisterExternalPayment").Produces<PaymentResponse>(201).Produces<PaymentResponse>(200)
            .Produces(400).Produces(403).Produces(404).Produces(409).Produces(422);
    }

    private static async Task<IResult> ListPayments(PaymentsDbContext db, TenantContext tenant, CancellationToken ct)
    {
        if (!tenant.HasTenant) return Results.Forbid();
        await db.Database.BeginTransactionAsync(ct); await Scope(db, tenant, ct);
        var payments = await db.Payments.AsNoTracking().OrderByDescending(x => x.PaidOn).ThenByDescending(x => x.RegisteredAt).ToListAsync(ct);
        var ids = payments.Select(x => x.Id).ToArray();
        var allocations = await db.Allocations.AsNoTracking().Where(x => ids.Contains(x.PaymentId)).ToListAsync(ct);
        await db.Database.CommitTransactionAsync(ct);
        var byPayment = allocations.ToLookup(x => x.PaymentId);
        return Results.Ok(payments.Select(x => ToResponse(x, byPayment[x.Id])).ToList());
    }

    private static async Task<IResult> RegisterExternalPayment(RegisterExternalPaymentRequest request, HttpContext context, IAntiforgery antiforgery,
        BillingDbContext billing, PaymentsDbContext payments, TenantContext tenant, TimeProvider clock, CancellationToken ct)
    {
        if (!tenant.HasTenant || tenant.DisciplineId is null) return Results.Forbid();
        if (!await Validate(antiforgery, context)) return Results.BadRequest(new { code = "invalid_antiforgery_token" });
        var key = context.Request.Headers[IdempotencyHeader].ToString().Trim();
        var errors = ValidateRequest(request, key, clock);
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        var feeIds = request.FeeIds.Distinct().OrderBy(x => x).ToArray();
        var method = request.Method.Trim(); var detail = Normalize(request.MethodDetail); var notes = Normalize(request.Notes);
        var hash = Hash(feeIds, method, detail, request.PaidOn, request.Amount, notes);
        var actor = new FeeSettlementActor(context.User.FindFirstValue(ClaimTypes.NameIdentifier)!, context.User.FindFirstValue(ClaimTypes.Role)!,
            context.User.FindFirstValue("session_id"), context.TraceIdentifier);

        // Unidad de trabajo única: Billing y Payments comparten conexión y transacción (ADR-0010).
        var connection = billing.Database.GetDbConnection();
        await billing.Database.OpenConnectionAsync(ct);
        try
        {
            await using var transaction = await billing.Database.BeginTransactionAsync(ct);
            payments.Database.SetDbConnection(connection);
            await payments.Database.UseTransactionAsync(transaction.GetDbTransaction(), ct);
            await Scope(billing, tenant, ct);

            var replay = await FindByKeyAsync(payments, key, hash, ct);
            if (replay is not null) { await transaction.RollbackAsync(ct); return replay; }

            var settlement = new FeeSettlementService(billing);
            var locked = await settlement.LockPendingAsync(feeIds, request.PaidOn, ct);
            if (locked.Failure == FeeSettlementFailure.FeeNotFound) { await transaction.RollbackAsync(ct); return Results.NotFound(new { code = "fee_not_found" }); }
            if (locked.Failure == FeeSettlementFailure.FeeNotPending) { await transaction.RollbackAsync(ct); return Results.Conflict(new { code = "fee_not_pending" }); }
            if (locked.Fees.Select(x => x.Currency).Distinct().Count() != 1)
            { await transaction.RollbackAsync(ct); return Results.UnprocessableEntity(new { code = "mixed_currencies" }); }
            if (request.Amount != locked.Total)
            {
                await transaction.RollbackAsync(ct);
                return Results.UnprocessableEntity(new { code = request.Amount < locked.Total ? "partial_payment_rejected" : "amount_exceeds_selected_fees", expectedAmount = locked.Total });
            }

            var now = clock.GetUtcNow();
            var payment = new Payment
            {
                Id = Guid.NewGuid(), ClubId = tenant.ClubId, DisciplineId = tenant.DisciplineId.Value, Origin = PaymentOrigins.External,
                Method = method, MethodDetail = detail, PaidOn = request.PaidOn, Amount = locked.Total, Currency = locked.Fees[0].Currency,
                Status = PaymentStatuses.Confirmed, RegisteredBy = actor.ActorId, RegisteredByRole = actor.ActorType, RegisteredAt = now,
                IdempotencyKey = key, RequestHash = hash, Notes = notes,
            };
            var allocations = locked.Fees.Select(fee => new PaymentAllocation
            {
                Id = Guid.NewGuid(), PaymentId = payment.Id, ClubId = payment.ClubId, DisciplineId = payment.DisciplineId, FeeId = fee.FeeId,
                EnrollmentId = fee.EnrollmentId, Period = fee.Period, FeeAmount = fee.FeeAmount, LateCharge = fee.LateCharge, Amount = fee.TotalDue, Currency = fee.Currency,
            }).ToList();
            payments.Payments.Add(payment); payments.Allocations.AddRange(allocations);
            payments.AuditEvents.Add(new PaymentsAuditEvent
            {
                AuditId = Guid.NewGuid(), OccurredAt = now, ClubId = payment.ClubId, DisciplineId = payment.DisciplineId, ActorId = actor.ActorId,
                ActorType = actor.ActorType, SessionId = actor.SessionId, Action = "payment.external.registered", ResourceType = "Payment",
                ResourceId = payment.Id.ToString(), Result = "succeeded",
                NewValues = JsonSerializer.Serialize(new { payment.Origin, payment.Method, payment.PaidOn, payment.Amount, payment.Currency, FeeIds = feeIds }),
                CorrelationId = actor.CorrelationId, SchemaVersion = 1,
            });
            await payments.SaveChangesAsync(ct);
            await settlement.SettleAsync(locked.Fees, payment.Id, FeeSettlementOrigins.External, now, actor, ct);
            await transaction.CommitAsync(ct);
            return Results.Created($"/api/payments/{payment.Id}", ToResponse(payment, allocations));
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Carrera con la misma clave o con otra imputación de la misma cuota: el estado confirmado decide.
            payments.ChangeTracker.Clear(); billing.ChangeTracker.Clear();
            await using var retry = await billing.Database.BeginTransactionAsync(ct);
            await payments.Database.UseTransactionAsync(retry.GetDbTransaction(), ct);
            await Scope(billing, tenant, ct);
            var replay = await FindByKeyAsync(payments, key, hash, ct);
            await retry.RollbackAsync(ct);
            return replay ?? Results.Conflict(new { code = "fee_not_pending" });
        }
        finally
        {
            await billing.Database.CloseConnectionAsync();
        }
    }

    private static async Task<IResult?> FindByKeyAsync(PaymentsDbContext payments, string key, string hash, CancellationToken ct)
    {
        var existing = await payments.Payments.AsNoTracking().SingleOrDefaultAsync(x => x.IdempotencyKey == key, ct);
        if (existing is null) return null;
        if (!string.Equals(existing.RequestHash, hash, StringComparison.Ordinal)) return Results.Conflict(new { code = "idempotency_key_reused" });
        var allocations = await payments.Allocations.AsNoTracking().Where(x => x.PaymentId == existing.Id).ToListAsync(ct);
        return Results.Ok(ToResponse(existing, allocations));
    }

    private static Dictionary<string, string[]> ValidateRequest(RegisterExternalPaymentRequest request, string key, TimeProvider clock)
    {
        var errors = new Dictionary<string, string[]>();
        if (key.Length is < 8 or > 100) errors[IdempotencyHeader] = ["Se requiere una clave idempotente de entre 8 y 100 caracteres."];
        if (request.FeeIds is null || request.FeeIds.Count == 0 || request.FeeIds.Contains(Guid.Empty))
            errors["feeIds"] = ["Seleccioná al menos una cuota."];
        else if (request.FeeIds.Distinct().Count() > MaxFeesPerPayment) errors["feeIds"] = [$"Se admiten hasta {MaxFeesPerPayment} cuotas por pago."];
        if (request.Method is null || !ExternalPaymentMethods.All.Contains(request.Method.Trim()))
            errors["method"] = ["El medio debe ser Cash, BankTransfer u Other."];
        if (request.MethodDetail?.Trim().Length > 200) errors["methodDetail"] = ["El detalle admite hasta 200 caracteres."];
        if (request.Notes?.Trim().Length > 500) errors["notes"] = ["Las observaciones admiten hasta 500 caracteres."];
        if (request.Amount <= 0 || decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero) != request.Amount)
            errors["amount"] = ["El importe debe ser positivo y admitir como máximo dos decimales."];
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), ArgentinaTimeZone).DateTime);
        if (request.PaidOn == default || request.PaidOn > today) errors["paidOn"] = ["La fecha de pago es obligatoria y no puede ser futura."];
        return errors;
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string Hash(Guid[] feeIds, string method, string? detail, DateOnly paidOn, decimal amount, string? notes)
    {
        var canonical = string.Join('|', string.Join(',', feeIds.Select(x => x.ToString("N"))), method, detail ?? string.Empty,
            paidOn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), amount.ToString("0.00", CultureInfo.InvariantCulture), notes ?? string.Empty);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical))).ToLowerInvariant();
    }

    private static PaymentResponse ToResponse(Payment x, IEnumerable<PaymentAllocation> allocations) => new(x.Id, x.ClubId, x.DisciplineId, x.Origin,
        x.Method, x.MethodDetail, x.PaidOn, x.Amount, x.Currency, x.Status, x.RegisteredBy, x.RegisteredByRole, x.RegisteredAt, x.Notes,
        allocations.OrderBy(a => a.Period).ThenBy(a => a.FeeId).Select(a => new PaymentAllocationResponse(a.FeeId, a.EnrollmentId, a.Period, a.FeeAmount, a.LateCharge, a.Amount, a.Currency)).ToList());

    private static async Task Scope(DbContext db, TenantContext tenant, CancellationToken ct)
    {
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.club_id', {tenant.ClubId.ToString()}, true)", ct);
        var discipline = tenant.DisciplineId?.ToString() ?? string.Empty;
        await db.Database.ExecuteSqlInterpolatedAsync($"SELECT set_config('app.discipline_id', {discipline}, true)", ct);
    }

    private static async Task<bool> Validate(IAntiforgery antiforgery, HttpContext context)
    {
        try { await antiforgery.ValidateRequestAsync(context); return true; } catch (AntiforgeryValidationException) { return false; }
    }
}
