namespace TuCuota.Modules.Sports.Registry;

public sealed class Enrollment
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid ProfileId { get; init; }
    public required Guid CategoryId { get; init; }
    public required bool IsActive { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public DateTimeOffset? InactivatedAt { get; set; }
}
