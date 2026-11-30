namespace TuCuota.Modules.Access.Identity;

public sealed class TenantAdministrativeSession
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid AccountId { get; init; }
    public required string SecurityStamp { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
    public AdministrativeAccount Account { get; init; } = null!;
}
