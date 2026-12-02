namespace TuCuota.Modules.Billing.Domain;

public static class BenefitKinds
{
    public const string FixedAmount = "FixedAmount";
    public const string Percentage = "Percentage";
    public const string Scholarship = "Scholarship";
}

public static class BenefitStatuses
{
    public const string Active = "Active";
    public const string Cancelled = "Cancelled";
}

public static class ScholarshipRuleKinds
{
    public const string FixedAmount = "FixedAmount";
    public const string Percentage = "Percentage";
}

public static class ScholarshipChangeScopes
{
    public const string CurrentBeneficiaries = "CurrentBeneficiaries";
    public const string NewAssignmentsOnly = "NewAssignmentsOnly";
}

public static class LateChargeModes
{
    public const string Fixed = "Fixed";
    public const string Percentage = "Percentage";
    public const string Progressive = "Progressive";
}

public sealed class ScholarshipType
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required string Name { get; set; }
    public required bool IsActive { get; set; }
    public required Guid CurrentRuleVersionId { get; set; }
    public required long Version { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }
}

public sealed class ScholarshipRuleVersion
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid ScholarshipTypeId { get; init; }
    public required int Number { get; init; }
    public required string Kind { get; init; }
    public required decimal Value { get; init; }
    public required string ChangeScope { get; init; }
    public required string CreatedBy { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}

public sealed class EnrollmentBenefit
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid EnrollmentId { get; init; }
    public required string Kind { get; init; }
    public decimal? Value { get; init; }
    public Guid? ScholarshipTypeId { get; init; }
    public Guid? ScholarshipRuleVersionId { get; set; }
    public required DateOnly StartPeriod { get; init; }
    public DateOnly? EndPeriod { get; set; }
    public required string Status { get; set; }
    public Guid? ReplacedByBenefitId { get; set; }
    public Guid? ReplacesBenefitId { get; init; }
    public required string CreatedBy { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }
    public required long Version { get; set; }

    public bool AppliesTo(DateOnly period) => Status == BenefitStatuses.Active && StartPeriod <= period && (EndPeriod is null || EndPeriod >= period);
}

public sealed class FeeAmountAdjustment
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid FeeId { get; init; }
    public Guid? PreviousBenefitId { get; init; }
    public Guid? BenefitId { get; init; }
    public required decimal PreviousAmount { get; init; }
    public required decimal NewAmount { get; init; }
    public required decimal PreviousLateCharge { get; init; }
    public required decimal NewLateCharge { get; init; }
    public required string Reason { get; init; }
    public required string ChangedBy { get; init; }
    public required DateTimeOffset ChangedAt { get; init; }
}

public sealed class LateChargePolicyVersion
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required int Number { get; init; }
    public required bool Enabled { get; init; }
    public required int GraceDays { get; init; }
    public string? Mode { get; init; }
    public decimal? FixedAmount { get; init; }
    public decimal? Percentage { get; init; }
    public string? Tiers { get; init; }
    public required string CreatedBy { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}
