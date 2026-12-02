namespace TuCuota.Modules.Sports.Importing;

public sealed class SportsImportBatch
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required string FileHash { get; init; }
    public required string OriginalFileName { get; init; }
    public required string UploadedBy { get; init; }
    public required int TotalRows { get; set; }
    public required int ValidRows { get; set; }
    public required int DuplicateRows { get; set; }
    public required int ErrorRows { get; set; }
    public required string Status { get; set; }
    public required int ImportedRows { get; set; }
    public string? ConfirmedBy { get; set; }
    public DateTimeOffset? ConfirmedAt { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
}
