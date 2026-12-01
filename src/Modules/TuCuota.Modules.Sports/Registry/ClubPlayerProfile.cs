namespace TuCuota.Modules.Sports.Registry;

public sealed class ClubPlayerProfile
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid PlayerId { get; init; }
    public required string FirstName { get; set; }
    public required string LastName { get; set; }
    public DateOnly? BirthDate { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? GuardianName { get; set; }
    public required bool IsActive { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }
}
