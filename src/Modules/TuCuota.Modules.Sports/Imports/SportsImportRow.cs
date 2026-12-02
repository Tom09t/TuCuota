namespace TuCuota.Modules.Sports.Importing;

public sealed class SportsImportRow
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid BatchId { get; init; }
    public required int RowNumber { get; init; }
    public required string Classification { get; init; }
    public string? ErrorCode { get; init; }
    public string? NormalizedDni { get; init; }
    public string? FirstName { get; init; }
    public string? LastName { get; init; }
    public string? CategoryName { get; init; }
    public Guid? CategoryId { get; init; }
    public DateOnly? BirthDate { get; init; }
    public string? Phone { get; init; }
    public string? Email { get; init; }
    public string? GuardianName { get; init; }
    public bool IsExcluded { get; set; }
    public string? ExcludedBy { get; set; }
    public DateTimeOffset? ExcludedAt { get; set; }
}
