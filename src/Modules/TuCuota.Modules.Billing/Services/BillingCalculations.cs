using System.Text.Json;
using TuCuota.Modules.Billing.Domain;

namespace TuCuota.Modules.Billing.Services;

public sealed record LateChargeTier(int FromDay, decimal Percentage);

public sealed record LateChargePolicySnapshot(bool Enabled, int GraceDays, string? Mode, decimal? FixedAmount,
    decimal? Percentage, IReadOnlyList<LateChargeTier> Tiers)
{
    public static readonly LateChargePolicySnapshot Disabled = new(false, 0, null, null, null, []);

    public static LateChargePolicySnapshot From(Fee fee) => new(fee.LateChargeEnabled, fee.LateChargeGraceDays, fee.LateChargeMode,
        fee.LateChargeFixedAmount, fee.LateChargePercentage, LateChargeTiersJson.Parse(fee.LateChargeTiers));

    public static LateChargePolicySnapshot From(LateChargePolicyVersion? policy) => policy is null ? Disabled
        : new(policy.Enabled, policy.GraceDays, policy.Mode, policy.FixedAmount, policy.Percentage, LateChargeTiersJson.Parse(policy.Tiers));
}

public static class LateChargeTiersJson
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    public static IReadOnlyList<LateChargeTier> Parse(string? json) =>
        string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize<List<LateChargeTier>>(json, Options) ?? [];
    public static string? Serialize(IReadOnlyList<LateChargeTier>? tiers) =>
        tiers is null || tiers.Count == 0 ? null : JsonSerializer.Serialize(tiers.OrderBy(x => x.FromDay), Options);
}

/// <summary>Estado económico de una cuota a una fecha civil de consulta.</summary>
public sealed record FeeAmountDue(bool IsOverdue, bool InGracePeriod, int DaysOverdue, decimal FeeAmount, decimal LateCharge, decimal TotalDue);

public static class BillingMoney
{
    public static decimal Round(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero);
    public static bool HasAtMostTwoDecimals(decimal value) => Round(value) == value;
    public static bool ValidPercentage(decimal value) => value > 0 && value <= 100 && decimal.Round(value, 4, MidpointRounding.AwayFromZero) == value;
}

public static class BenefitCalculator
{
    /// <summary>Calcula el importe de cuota para un beneficio ya resuelto (modalidad efectiva y valor).</summary>
    public static decimal Apply(decimal baseAmount, string? effectiveKind, decimal? value) => effectiveKind switch
    {
        null => baseAmount,
        ScholarshipRuleKinds.FixedAmount => value!.Value,
        ScholarshipRuleKinds.Percentage => BillingMoney.Round(baseAmount * (100m - value!.Value) / 100m),
        _ => throw new InvalidOperationException($"Unsupported benefit kind {effectiveKind}."),
    };

    /// <summary>Resuelve la modalidad efectiva: las becas se calculan con su versión de reglas.</summary>
    public static (string? Kind, decimal? Value) Resolve(EnrollmentBenefit? benefit, ScholarshipRuleVersion? rule) => benefit?.Kind switch
    {
        null => (null, null),
        BenefitKinds.FixedAmount => (ScholarshipRuleKinds.FixedAmount, benefit.Value),
        BenefitKinds.Percentage => (ScholarshipRuleKinds.Percentage, benefit.Value),
        BenefitKinds.Scholarship => (rule!.Kind, rule.Value),
        _ => throw new InvalidOperationException($"Unsupported benefit kind {benefit.Kind}."),
    };
}

public static class LateChargeCalculator
{
    /// <summary>
    /// Calcula el recargo con la política histórica de la cuota. Los días de atraso se cuentan desde el vencimiento;
    /// durante la gracia no hay recargo; la modalidad progresiva aplica sólo el porcentaje del tramo alcanzado.
    /// </summary>
    public static FeeAmountDue Calculate(DateOnly dueDate, decimal feeAmount, LateChargePolicySnapshot policy, DateOnly asOf)
    {
        var daysOverdue = Math.Max(0, asOf.DayNumber - dueDate.DayNumber);
        var isOverdue = daysOverdue > 0;
        var inGrace = isOverdue && daysOverdue <= policy.GraceDays;
        var charge = 0m;
        if (isOverdue && !inGrace && policy.Enabled)
        {
            charge = policy.Mode switch
            {
                LateChargeModes.Fixed => policy.FixedAmount ?? 0m,
                LateChargeModes.Percentage => BillingMoney.Round(feeAmount * (policy.Percentage ?? 0m) / 100m),
                LateChargeModes.Progressive => policy.Tiers.Where(x => x.FromDay <= daysOverdue).OrderByDescending(x => x.FromDay)
                    .Select(x => BillingMoney.Round(feeAmount * x.Percentage / 100m)).FirstOrDefault(),
                _ => 0m,
            };
        }
        return new FeeAmountDue(isOverdue, inGrace && policy.Enabled, daysOverdue, feeAmount, charge, feeAmount + charge);
    }

    public static string? Validate(bool enabled, int graceDays, string? mode, decimal? fixedAmount, decimal? percentage, IReadOnlyList<LateChargeTier>? tiers)
    {
        if (graceDays is < 0 or > 365) return "Los días de gracia deben estar entre 0 y 365.";
        if (!enabled) return null;
        switch (mode)
        {
            case LateChargeModes.Fixed:
                return fixedAmount is > 0 && BillingMoney.HasAtMostTwoDecimals(fixedAmount.Value) ? null : "El recargo fijo debe ser positivo y tener como máximo dos decimales.";
            case LateChargeModes.Percentage:
                return percentage is { } p && BillingMoney.ValidPercentage(p) ? null : "El porcentaje debe ser mayor que 0 y como máximo 100.";
            case LateChargeModes.Progressive:
                if (tiers is null || tiers.Count is 0 or > 20) return "La modalidad progresiva requiere entre 1 y 20 tramos.";
                if (tiers.Any(x => x.FromDay < 1 || !BillingMoney.ValidPercentage(x.Percentage))) return "Cada tramo requiere un día inicial positivo y un porcentaje mayor que 0 y como máximo 100.";
                if (tiers.Select(x => x.FromDay).Distinct().Count() != tiers.Count) return "Los tramos no pueden repetir el día inicial.";
                return null;
            default:
                return "La modalidad debe ser Fixed, Percentage o Progressive.";
        }
    }
}

