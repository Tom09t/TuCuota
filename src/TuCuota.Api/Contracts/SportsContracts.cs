namespace TuCuota.Api.Contracts;

public sealed record CreateSportsCategoryRequest(string Name);
public sealed record SportsCategoryResponse(Guid Id, Guid ClubId, Guid DisciplineId, string Name, bool IsActive,
    DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);
public sealed record CreatePlayerEnrollmentRequest(string Dni, string FirstName, string LastName, Guid CategoryId,
    DateOnly? BirthDate = null, string? Phone = null, string? Email = null, string? GuardianName = null);
public sealed record PlayerEnrollmentResponse(Guid EnrollmentId, Guid PlayerId, Guid ProfileId, Guid ClubId,
    Guid DisciplineId, Guid CategoryId, string CategoryName, string Dni, string FirstName, string LastName,
    DateOnly? BirthDate, string? Phone, string? Email, string? GuardianName, bool IsActive, DateTimeOffset CreatedAt);
