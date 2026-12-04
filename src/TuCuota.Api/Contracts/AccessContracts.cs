namespace TuCuota.Api.Contracts;

public sealed record AntiforgeryTokenResponse(string Token, string HeaderName);
/// <summary>Ingreso por correo y contraseña. <c>ClubId</c> o <c>Superadministrator</c> eligen el ámbito cuando el correo tiene varios.</summary>
public sealed record LoginRequest(string Email, string Password, Guid? ClubId = null, bool? Superadministrator = null);
public sealed record RequestPasswordRecoveryRequest(string Email);
public sealed record ResetPasswordRequest(string Token, string NewPassword);
/// <summary>Ámbito disponible para un correo con varias cuentas; sólo se informa después de validar la contraseña.</summary>
public sealed record LoginChoice(Guid? ClubId, string ClubName, string Role, string? DisciplineName, bool Superadministrator);
public sealed record CurrentSessionResponse(bool Authenticated, string? Email, string? Role = null, Guid? ClubId = null,
    string? ClubSlug = null, Guid? DisciplineId = null, List<LoginChoice>? Choices = null);
/// <summary>Alta de club con sus disciplinas y administradores opcionales; todo o nada.</summary>
public sealed record CreateClubRequest(string Name, string Slug, CreateFirstDelegateRequest? ClubAdministrator = null,
    List<CreateClubDisciplineRequest>? Disciplines = null);
public sealed record CreateClubDisciplineRequest(string Name, string Slug, CreateFirstDisciplineAdministratorRequest? Administrator = null);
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

