namespace TuCuota.Api.Contracts;

public sealed record AntiforgeryTokenResponse(string Token, string HeaderName);
public sealed record LoginRequest(string Email, string Password, string? ClubSlug = null);
public sealed record RequestPasswordRecoveryRequest(string ClubSlug, string Email);
public sealed record ResetPasswordRequest(string ClubSlug, string Token, string NewPassword);
public sealed record CurrentSessionResponse(bool Authenticated, string? Email, string? Role = null, Guid? ClubId = null,
    string? ClubSlug = null, Guid? DisciplineId = null);
public sealed record CreateClubRequest(string Name, string Slug);
public sealed record ClubResponse(Guid Id, string Name, string Slug, bool IsActive, DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt, DateTimeOffset? InactivatedAt, DateTimeOffset? ReactivatedAt);
public sealed record ClubStatusRequest(string Reason);
public sealed record UpdateClubIdentityRequest(string DisplayName, string? LogoUrl, string PrimaryColor,
    string SecondaryColor, string? CoverImageUrl);
public sealed record ClubIdentityResponse(Guid ClubId, string Slug, string DisplayName, string? LogoUrl,
    string PrimaryColor, string SecondaryColor, string? CoverImageUrl, DateTimeOffset UpdatedAt);
public sealed record CreateDisciplineRequest(string Name, string Slug);
public sealed record DisciplineStatusRequest(string Reason);
public sealed record DisciplineResponse(Guid Id, Guid ClubId, string Name, string Slug, bool IsActive,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? InactivatedAt, DateTimeOffset? ReactivatedAt);
public sealed record CreateFirstDelegateRequest(string Email, string Password);
public sealed record CreateFirstDisciplineAdministratorRequest(string Email, string Password);
public sealed record DelegateStatusRequest(string Reason);
public sealed record AdministrativeAccountResponse(Guid Id, Guid ClubId, Guid? DisciplineId, string Email, string Role,
    bool IsActive, DateTimeOffset CreatedAt);

