namespace TuCuota.Modules.Access.Identity;

public sealed class PlatformAdministrator
{
    public required Guid Id { get; init; }
    public required string Email { get; init; }
    public required string NormalizedEmail { get; init; }
    public required string PasswordHash { get; set; }
    public required string SecurityStamp { get; set; }
    public required bool IsActive { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
}
