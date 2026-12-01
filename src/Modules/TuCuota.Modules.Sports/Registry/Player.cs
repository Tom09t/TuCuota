namespace TuCuota.Modules.Sports.Registry;

public sealed class Player
{
    public required Guid Id { get; init; }
    public required string NormalizedDni { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
}
