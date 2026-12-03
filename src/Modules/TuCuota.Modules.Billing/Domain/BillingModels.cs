namespace TuCuota.Modules.Billing.Domain;

public sealed class DisciplineBillingConfiguration
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required int GenerationDay { get; set; }
    public required int DueDay { get; set; }
    public required string TimeZoneId { get; set; }
    public required long Version { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }
}

public sealed class CategoryPriceVersion
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid CategoryId { get; init; }
    public required decimal Amount { get; set; }
    public required string Currency { get; init; }
    public required DateOnly EffectiveFrom { get; init; }
    public required string ChangedBy { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
}

public sealed class FeeGenerationRun
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required DateOnly Period { get; init; }
    public required string Status { get; set; }
    public required DateTimeOffset ScheduledAt { get; init; }
    public required DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public required int GeneratedCount { get; set; }
    public string? ErrorCode { get; set; }
}

public sealed class Fee
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid EnrollmentId { get; init; }
    public required Guid CategoryId { get; init; }
    public required Guid CategoryPriceVersionId { get; init; }
    public required Guid GenerationRunId { get; init; }
    public required DateOnly Period { get; init; }
    public required DateOnly DueDate { get; init; }
    public required decimal BaseAmount { get; init; }
    public required decimal Amount { get; set; }
    public required string Currency { get; init; }
    public required string Status { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public Guid? BenefitId { get; set; }
    public string? BenefitKind { get; set; }
    public decimal? BenefitValue { get; set; }
    public Guid? ScholarshipRuleVersionId { get; set; }
    public Guid? LateChargePolicyVersionId { get; init; }
    public bool LateChargeEnabled { get; init; }
    public int LateChargeGraceDays { get; init; }
    public string? LateChargeMode { get; init; }
    public decimal? LateChargeFixedAmount { get; init; }
    public decimal? LateChargePercentage { get; init; }
    public string? LateChargeTiers { get; init; }
    public long Version { get; set; }
    public DateTimeOffset? SettledAt { get; set; }
    public Guid? SettlementId { get; set; }
    public string? SettlementOrigin { get; set; }
}

public static class FeeStatuses
{
    public const string Pending = "Pending";
    public const string Paid = "Paid";
}

public static class FeeSettlementOrigins
{
    public const string External = "External";
    public const string Gateway = "Gateway";
}

public sealed class BillingAuditEvent
{
    public required Guid AuditId { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required string ActorId { get; init; }
    public required string ActorType { get; init; }
    public string? SessionId { get; init; }
    public required string Action { get; init; }
    public required string ResourceType { get; init; }
    public required string ResourceId { get; init; }
    public required string Result { get; init; }
    public string? PreviousValues { get; init; }
    public string? NewValues { get; init; }
    public required string CorrelationId { get; init; }
    public required int SchemaVersion { get; init; }
}
