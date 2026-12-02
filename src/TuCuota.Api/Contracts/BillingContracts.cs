namespace TuCuota.Api.Contracts;

public sealed record BillingConfigurationResponse(Guid Id, Guid ClubId, Guid DisciplineId, int GenerationDay,
    int DueDay, string TimeZoneId, long Version, DateTimeOffset UpdatedAt);
public sealed record UpdateBillingConfigurationRequest(int GenerationDay, int DueDay, long ExpectedVersion);
public sealed record CategoryPriceResponse(Guid Id, Guid CategoryId, decimal Amount, string Currency,
    DateOnly EffectiveFrom, DateTimeOffset CreatedAt);
public sealed record UpdateCategoryPriceRequest(decimal Amount);
public sealed record FeeResponse(Guid Id, Guid EnrollmentId, Guid CategoryId, DateOnly Period, DateOnly DueDate,
    decimal BaseAmount, decimal Amount, string Currency, string Status, DateTimeOffset CreatedAt,
    DateTimeOffset? SettledAt, string? SettlementOrigin);
public sealed record FeeGenerationRunResponse(Guid Id, DateOnly Period, string Status, DateTimeOffset ScheduledAt,
    DateTimeOffset StartedAt, DateTimeOffset? CompletedAt, int GeneratedCount, string? ErrorCode);
public sealed record FeeAmountDueResponse(Guid Id, Guid EnrollmentId, Guid CategoryId, DateOnly Period, DateOnly DueDate,
    decimal BaseAmount, decimal Amount, string Currency, string Status, Guid? BenefitId, string? BenefitKind, decimal? BenefitValue,
    DateOnly AsOf, bool IsOverdue, bool InGracePeriod, int DaysOverdue, decimal LateCharge, decimal TotalDue,
    LateChargePolicySnapshotResponse LateChargePolicy, long Version);
public sealed record LateChargeTierDto(int FromDay, decimal Percentage);
public sealed record LateChargePolicySnapshotResponse(bool Enabled, int GraceDays, string? Mode, decimal? FixedAmount, decimal? Percentage,
    IReadOnlyList<LateChargeTierDto> Tiers);
public sealed record LateChargePolicyResponse(Guid Id, int Number, bool Enabled, int GraceDays, string? Mode, decimal? FixedAmount,
    decimal? Percentage, IReadOnlyList<LateChargeTierDto> Tiers, DateTimeOffset CreatedAt);
public sealed record UpdateLateChargePolicyRequest(bool Enabled, int GraceDays, string? Mode, decimal? FixedAmount, decimal? Percentage,
    IReadOnlyList<LateChargeTierDto>? Tiers, int ExpectedNumber);
public sealed record ScholarshipRuleResponse(Guid Id, int Number, string Kind, decimal Value, string ChangeScope, DateTimeOffset CreatedAt);
public sealed record ScholarshipTypeResponse(Guid Id, string Name, bool IsActive, long Version, ScholarshipRuleResponse CurrentRule,
    IReadOnlyList<ScholarshipRuleResponse> History);
public sealed record CreateScholarshipTypeRequest(string Name, string Kind, decimal Value);
public sealed record ChangeScholarshipRulesRequest(string Kind, decimal Value, string Scope, long ExpectedVersion);
public sealed record ChangeScholarshipStatusRequest(bool IsActive, long ExpectedVersion);
public sealed record AssignBenefitRequest(Guid EnrollmentId, string Kind, decimal? Value, Guid? ScholarshipTypeId, DateOnly StartPeriod, DateOnly? EndPeriod);
public sealed record ReplaceBenefitRequest(AssignBenefitRequest Replacement, bool Confirmed, long ExpectedVersion);
public sealed record EndBenefitRequest(DateOnly EndPeriod, long ExpectedVersion);
public sealed record BenefitResponse(Guid Id, Guid EnrollmentId, string Kind, decimal? Value, Guid? ScholarshipTypeId, Guid? ScholarshipRuleVersionId,
    DateOnly StartPeriod, DateOnly? EndPeriod, string Status, Guid? ReplacesBenefitId, Guid? ReplacedByBenefitId, string CreatedBy,
    DateTimeOffset CreatedAt, long Version);
public sealed record FeeAdjustmentResponse(Guid Id, Guid FeeId, Guid? PreviousBenefitId, Guid? BenefitId, decimal PreviousAmount, decimal NewAmount,
    decimal PreviousLateCharge, decimal NewLateCharge, string Reason, string ChangedBy, DateTimeOffset ChangedAt);
public sealed record BenefitMutationResponse(BenefitResponse Benefit, BenefitResponse? Replaced, FeeAdjustmentResponse? CurrentFeeAdjustment);
public sealed record BenefitConflictResponse(string Code, string Message, BenefitResponse? Conflicting, long? CurrentVersion);
public sealed record FeeRegularizationItemResponse(Guid Id, Guid EnrollmentId, Guid CategoryId, DateOnly Period, DateOnly DueDate, decimal BaseAmount,
    decimal Amount, string Currency, Guid? BenefitId, string? BenefitKind, bool Excluded, string? ExclusionReason, Guid? FeeId, long Version);
public sealed record FeeRegularizationResponse(Guid Id, string Status, string CreatedBy, DateTimeOffset CreatedAt, string? ConfirmedBy,
    DateTimeOffset? ConfirmedAt, long Version, IReadOnlyList<FeeRegularizationItemResponse> Items);
public sealed record ReviewRegularizationItemRequest(DateOnly DueDate, bool Excluded, string? Reason, long ExpectedVersion);
public sealed record ConfirmRegularizationRequest(long ExpectedVersion);
