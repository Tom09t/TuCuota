namespace TuCuota.Modules.Access.Clubs;

/// <summary>Escudo del club subido como archivo (CON-029). Una fila por club; reemplazar actualiza la fila.</summary>
public sealed class ClubLogo
{
    public required Guid ClubId { get; init; }
    public required string ContentType { get; set; }
    public required byte[] Content { get; set; }
    public required string Sha256 { get; set; }
    public required DateTimeOffset UploadedAt { get; set; }
    public required string UploadedBy { get; set; }
}
