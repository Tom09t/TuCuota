namespace TuCuota.Modules.Access.Auditing;

public sealed class FunctionalAuditEvent
{
    public required Guid AuditId { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
    public required Guid ClubId { get; init; }
    public Guid? DisciplineId { get; init; }
    public required string ActorId { get; init; }
    public required string ActorType { get; init; }
    public string? SessionId { get; init; }
    public required string Module { get; init; }
    public required string Action { get; init; }
    public required string ResourceType { get; init; }
    public required string ResourceId { get; init; }
    public required string Result { get; init; }
    public string? Reason { get; init; }
    public string? PreviousValues { get; init; }
    public string? NewValues { get; init; }
    public required string CorrelationId { get; init; }
    public Guid? CausationId { get; init; }
    public required string Channel { get; init; }
    public required int SchemaVersion { get; init; }
}
