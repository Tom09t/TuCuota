namespace TuCuota.Modules.Access.Clubs;

public sealed class Discipline
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required string Name { get; set; }
    public required string Slug { get; set; }
    public required bool IsActive { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? InactivatedAt { get; set; }
    public DateTimeOffset? ReactivatedAt { get; set; }
}
