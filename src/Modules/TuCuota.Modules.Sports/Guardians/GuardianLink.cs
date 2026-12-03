namespace TuCuota.Modules.Sports.Guardians;

/// <summary>
/// Vínculo autorizado entre un responsable (identidad de Access, referida por id opaco) y la inscripción de un jugador
/// en una disciplina (SPEC-016). Lo crea y revoca un administrador; nunca el responsable.
/// </summary>
public sealed class GuardianLink
{
    public required Guid Id { get; init; }
    public required Guid ClubId { get; init; }
    public required Guid DisciplineId { get; init; }
    public required Guid EnrollmentId { get; init; }
    public required Guid GuardianId { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required string CreatedBy { get; init; }
    public DateTimeOffset? RevokedAt { get; set; }
    public string? RevokedBy { get; set; }
    public string? RevocationReason { get; set; }
}
