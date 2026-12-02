namespace TuCuota.Api.Contracts;

public sealed record BillingConfigurationResponse(Guid Id, Guid ClubId, Guid DisciplineId, int GenerationDay,
    int DueDay, string TimeZoneId, long Version, DateTimeOffset UpdatedAt);
public sealed record UpdateBillingConfigurationRequest(int GenerationDay, int DueDay, long ExpectedVersion);
public sealed record CategoryPriceResponse(Guid Id, Guid CategoryId, decimal Amount, string Currency,
    DateOnly EffectiveFrom, DateTimeOffset CreatedAt);
public sealed record UpdateCategoryPriceRequest(decimal Amount);
public sealed record FeeResponse(Guid Id, Guid EnrollmentId, Guid CategoryId, DateOnly Period, DateOnly DueDate,
    decimal BaseAmount, decimal Amount, string Currency, string Status, DateTimeOffset CreatedAt);
public sealed record FeeGenerationRunResponse(Guid Id, DateOnly Period, string Status, DateTimeOffset ScheduledAt,
    DateTimeOffset StartedAt, DateTimeOffset? CompletedAt, int GeneratedCount, string? ErrorCode);
