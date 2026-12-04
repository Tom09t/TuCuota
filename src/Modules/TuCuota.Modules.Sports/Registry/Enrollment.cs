namespace TuCuota.Modules.Sports.Registry;

public sealed class Enrollment
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid ProfileId { get; init; }
    public required Guid CategoryId { get; set; }
    public required bool IsActive { get; set; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required DateTimeOffset UpdatedAt { get; set; }
    public DateTimeOffset? InactivatedAt { get; set; }
    /// <summary>Eliminación lógica (CON-027): sale del padrón y no genera cuotas; cuotas, pagos e historial se conservan.</summary>
    public DateTimeOffset? DeletedAt { get; set; }
    public string? DeletedBy { get; set; }
}
