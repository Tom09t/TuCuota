namespace TuCuota.Modules.Sports.Registry;

public sealed class SportsCategory
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required string Name { get; set; }
    public required bool IsActive { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }
}
