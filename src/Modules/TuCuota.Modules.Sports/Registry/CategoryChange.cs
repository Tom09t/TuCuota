namespace TuCuota.Modules.Sports.Registry;

public sealed class CategoryChange
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid EnrollmentId { get; init; }
    public required Guid PreviousCategoryId { get; init; }
    public required Guid NewCategoryId { get; init; }
    public required DateTimeOffset ChangedAt { get; init; }
}
