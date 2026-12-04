namespace TuCuota.Modules.Access.Identity;

/// <summary>
/// Índice global de correos administrativos para ingresar sin indicar el club (2026-12-04). Lo mantiene un disparador de
/// <c>access.administrative_accounts</c>; sólo guarda la ubicación de la cuenta, nunca credenciales ni estado.
/// </summary>
public sealed class AdministrativeLoginEntry
{
    public required Guid AccountId { get; init; }
    public required Guid ClubId { get; init; }
    public required string NormalizedEmail { get; init; }
}
