namespace TuCuota.Modules.Sports.Registry;

public sealed class OccasionalParticipation
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid EnrollmentId { get; init; }
    public required Guid CategoryId { get; init; }
    public required DateOnly ParticipationDate { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}
