namespace TuCuota.Api.Contracts;

public sealed record AntiforgeryTokenResponse(string Token, string HeaderName);
public sealed record LoginRequest(string Email, string Password);
public sealed record CurrentSessionResponse(bool Authenticated, string? Email);
public sealed record CreateClubRequest(string Name, string Slug);
public sealed record ClubResponse(Guid Id, string Name, string Slug, bool IsActive, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

