namespace TuCuota.Modules.Access.Clubs;

public sealed class Club
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string Slug { get; init; }
    public required string DisplayName { get; set; }
    public string? LogoUrl { get; set; }
    public required string PrimaryColor { get; set; }
    public required string SecondaryColor { get; set; }
    public string? CoverImageUrl { get; set; }
    public required bool IsActive { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? InactivatedAt { get; set; }
    public DateTimeOffset? ReactivatedAt { get; set; }
}
