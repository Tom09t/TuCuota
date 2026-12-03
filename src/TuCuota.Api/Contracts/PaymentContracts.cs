namespace TuCuota.Api.Contracts;

public sealed record RegisterExternalPaymentRequest(IReadOnlyList<Guid> FeeIds, string Method, string? MethodDetail,
    DateOnly PaidOn, decimal Amount, string? Notes);
public sealed record PaymentAllocationResponse(Guid FeeId, Guid EnrollmentId, DateOnly Period, decimal FeeAmount, decimal LateCharge,
    decimal Amount, string Currency);
public sealed record PaymentResponse(Guid Id, Guid ClubId, Guid DisciplineId, string Origin, string Method, string? MethodDetail,
    DateOnly PaidOn, decimal Amount, string Currency, string Status, string RegisteredBy, string RegisteredByRole,
    DateTimeOffset RegisteredAt, string? Notes, IReadOnlyList<PaymentAllocationResponse> Allocations, PaymentReversalResponse? Reversal = null);
public sealed record ReversePaymentRequest(string Reason);
public sealed record PaymentReversalResponse(Guid Id, string Reason, string ReversedBy, string ReversedByRole, DateTimeOffset ReversedAt);
