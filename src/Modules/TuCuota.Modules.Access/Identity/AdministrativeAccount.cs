namespace TuCuota.Modules.Access.Identity;

public sealed class AdministrativeAccount
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public Guid? DisciplineId { get; init; }
    public required string Email { get; init; }
    public required string NormalizedEmail { get; init; }
    public required string PasswordHash { get; set; }
    public required string SecurityStamp { get; set; }
    public required string Role { get; init; }
    public required bool IsActive { get; set; }
    public int FailedLoginCount { get; set; }
    public DateTimeOffset? LockoutEnd { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
}
