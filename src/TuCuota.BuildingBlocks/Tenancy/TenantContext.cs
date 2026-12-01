namespace TuCuota.BuildingBlocks.Tenancy;

public sealed class TenantContext
{
    public Guid ClubId { get; private set; }
    public Guid? DisciplineId { get; private set; }
    public bool HasTenant => ClubId != Guid.Empty;

    public void SetClub(Guid clubId)
    {
        if (clubId == Guid.Empty) throw new ArgumentException("ClubId must not be empty.", nameof(clubId));
        if (HasTenant && ClubId != clubId) throw new InvalidOperationException("The tenant cannot change during a unit of work.");
        ClubId = clubId;
        DisciplineId = null;
    }

    public void SetDiscipline(Guid clubId, Guid disciplineId)
    {
        if (disciplineId == Guid.Empty) throw new ArgumentException("DisciplineId must not be empty.", nameof(disciplineId));
        SetClub(clubId);
        DisciplineId = disciplineId;
    }

    public static TenantContext Global() => new();
    public static TenantContext ForClub(Guid clubId)
    {
        var context = new TenantContext();
        context.SetClub(clubId);
        return context;
    }
}
