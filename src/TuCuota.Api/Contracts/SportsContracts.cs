namespace TuCuota.Api.Contracts;

public sealed record CreateSportsCategoryRequest(string Name);
public sealed record UpdateSportsCategoryRequest(string Name);
public sealed record UpdateSportsCategoryStatusRequest(bool IsActive);
public sealed record SportsCategoryResponse(Guid Id, Guid ClubId, Guid DisciplineId, string Name, bool IsActive,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
/// <summary>Responsable cargado en el alta del jugador (CON-026).</summary>
public sealed record EnrollmentGuardianRequest(string FullName, string Email);
/// <summary>Alta de jugador. Sin responsables, <see cref="Email"/> es obligatorio y el jugador queda como contacto del portal (CON-026).</summary>
public sealed record CreatePlayerEnrollmentRequest(string Dni, string FirstName, string LastName, Guid CategoryId,
    DateOnly? BirthDate = null, string? Phone = null, string? Email = null, string? GuardianName = null,
    IReadOnlyList<EnrollmentGuardianRequest>? Guardians = null);
public sealed record UpdatePlayerProfileRequest(string FirstName, string LastName, DateOnly? BirthDate = null,
    string? Phone = null, string? Email = null, string? GuardianName = null);
public sealed record UpdateEnrollmentStatusRequest(bool IsActive);
public sealed record ChangeEnrollmentCategoryRequest(Guid CategoryId);
public sealed record PlayerEnrollmentResponse(Guid EnrollmentId, Guid PlayerId, Guid ProfileId, Guid ClubId,
    Guid DisciplineId, Guid CategoryId, string CategoryName, string Dni, string FirstName, string LastName,
    DateOnly? BirthDate, string? Phone, string? Email, string? GuardianName, bool IsActive, DateTimeOffset CreatedAt);
public sealed record CategoryChangeResponse(Guid Id, Guid EnrollmentId, Guid PreviousCategoryId, Guid NewCategoryId,
    DateTimeOffset ChangedAt);
public sealed record SportsImportBatchResponse(Guid Id, string OriginalFileName, string FileHash, int TotalRows,
    int ValidRows, int DuplicateRows, int ErrorRows, string Status, int ImportedRows, string UploadedBy,
    DateTimeOffset CreatedAt, string? ConfirmedBy, DateTimeOffset? ConfirmedAt,
    IReadOnlyList<SportsImportRowResponse> Rows);
public sealed record SportsImportRowResponse(int RowNumber, string Classification, string? ErrorCode,
    string? Dni, string? FirstName, string? LastName, string? CategoryName, Guid? CategoryId,
    DateOnly? BirthDate, string? Phone, string? Email, string? GuardianName, bool IsExcluded,
    string? ExcludedBy, DateTimeOffset? ExcludedAt);
public sealed record UpdateSportsImportRowExclusionRequest(bool IsExcluded);
/// <summary>Editar un responsable (CON-027).</summary>
public sealed record UpdateGuardianLinkRequest(string GuardianFullName, string GuardianEmail);
