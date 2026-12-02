using Microsoft.EntityFrameworkCore;
using TuCuota.Modules.Commercial.Domain;
using TuCuota.Modules.Commercial.Persistence;

namespace TuCuota.Modules.Commercial.Services;

/// <summary>
/// Alertas comerciales informativas a 30, 15 y 7 días y al vencer (SPEC-007). Ante anticipación insuficiente se genera
/// sólo la alerta del plazo más corto ya alcanzado. Al cambiar la situación, las alertas anteriores se resuelven.
/// </summary>
public sealed class CommercialAlertService(CommercialDbContext db)
{
    public static readonly int[] Thresholds = [30, 15, 7, 0];

    public async Task<int> ProcessAsync(DateOnly today, CancellationToken ct)
    {
        var contracts = await db.Contracts.ToListAsync(ct);
        var service = new ContractService(db); var created = 0; var now = DateTimeOffset.UtcNow;
        foreach (var contract in contracts)
        {
            var targets = new List<(string Kind, DateOnly Date)>();
            var expiry = await service.ExpiryDateAsync(contract, today, ct);
            if (expiry is { } end)
            {
                if (contract.ContinuityUntil is { } until && until > end) targets.Add((CommercialAlertKinds.ContinuityExpiry, until));
                else targets.Add((CommercialAlertKinds.ContractExpiry, end));
            }
            var active = await db.Alerts.Where(x => x.ContractId == contract.Id && x.ResolvedAt == null
                && (x.Kind == CommercialAlertKinds.ContractExpiry || x.Kind == CommercialAlertKinds.ContinuityExpiry)).ToListAsync(ct);
            foreach (var alert in active.Where(a => !targets.Contains((a.Kind, a.TargetDate)))) alert.ResolvedAt = now;
            foreach (var (kind, date) in targets)
            {
                var daysLeft = date.DayNumber - today.DayNumber;
                var threshold = Thresholds.Where(x => daysLeft <= x).Cast<int?>().LastOrDefault();
                if (threshold is null) continue;
                if (await db.Alerts.AnyAsync(x => x.ContractId == contract.Id && x.Kind == kind && x.TargetDate == date && x.ThresholdDays <= threshold, ct)) continue;
                db.Alerts.Add(new CommercialAlert { Id = Guid.NewGuid(), ClubId = contract.ClubId, DisciplineId = contract.DisciplineId, ContractId = contract.Id,
                    Kind = kind, TargetDate = date, ThresholdDays = threshold.Value, ResponsibleName = contract.ResponsibleName, CreatedAt = now });
                created++;
            }
        }
        await db.SaveChangesAsync(ct);
        return created;
    }
}
