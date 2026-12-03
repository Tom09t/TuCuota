using TuCuota.Modules.Billing.Domain;
using TuCuota.Modules.Billing.Services;

namespace TuCuota.IntegrationTests;

public sealed class BillingCalculationTests
{
    private static readonly DateOnly Due = new(2027, 3, 10);

    [Fact]
    [Trait("AC", "AC-003-13")]
    public void DisabledPolicyAddsNoCharge()
    {
        var result = LateChargeCalculator.Calculate(Due, 10000m, new LateChargePolicySnapshot(false, 0, LateChargeModes.Fixed, 500m, null, []), new DateOnly(2027, 4, 30));
        Assert.True(result.IsOverdue); Assert.Equal(0m, result.LateCharge); Assert.Equal(10000m, result.TotalDue);
    }

    [Theory]
    [Trait("AC", "AC-003-14")]
    [InlineData(10, false, false, 0)]
    [InlineData(11, true, true, 0)]
    [InlineData(15, true, true, 0)]
    [InlineData(16, true, false, 500)]
    public void GraceDaysDelayTheChargeUntilTheFollowingDay(int day, bool overdue, bool inGrace, int expectedCharge)
    {
        var policy = new LateChargePolicySnapshot(true, 5, LateChargeModes.Fixed, 500m, null, []);
        var result = LateChargeCalculator.Calculate(Due, 10000m, policy, new DateOnly(2027, 3, day));
        Assert.Equal(overdue, result.IsOverdue); Assert.Equal(inGrace, result.InGracePeriod); Assert.Equal(expectedCharge, result.LateCharge);
    }

    [Fact]
    [Trait("AC", "AC-003-15")]
    public void PercentageChargeIsSeparatedAndRoundedAwayFromZero()
    {
        var result = LateChargeCalculator.Calculate(Due, 10000.25m, new LateChargePolicySnapshot(true, 0, LateChargeModes.Percentage, null, 2.5m, []), new DateOnly(2027, 3, 11));
        Assert.Equal(10000.25m, result.FeeAmount); Assert.Equal(250.01m, result.LateCharge); Assert.Equal(10250.26m, result.TotalDue);
    }

    [Theory]
    [Trait("AC", "AC-003-15")]
    [InlineData(1, 0)]
    [InlineData(3, 0)]
    [InlineData(4, 500)]
    [InlineData(10, 500)]
    [InlineData(11, 1000)]
    [InlineData(90, 1000)]
    public void ProgressiveChargeAppliesOnlyTheReachedTierCountedFromDueDateAfterGrace(int daysOverdue, int expectedCharge)
    {
        var policy = new LateChargePolicySnapshot(true, 3, LateChargeModes.Progressive, null, null, [new(11, 10m), new(1, 5m)]);
        var result = LateChargeCalculator.Calculate(Due, 10000m, policy, Due.AddDays(daysOverdue));
        Assert.Equal(expectedCharge, result.LateCharge);
    }

    [Fact]
    public void ProgressiveWithoutReachedTierHasNoCharge()
    {
        var policy = new LateChargePolicySnapshot(true, 0, LateChargeModes.Progressive, null, null, [new(5, 5m)]);
        Assert.Equal(0m, LateChargeCalculator.Calculate(Due, 10000m, policy, Due.AddDays(4)).LateCharge);
    }

    [Theory]
    [InlineData("10000", null, null, "10000")]
    [InlineData("10000", ScholarshipRuleKinds.FixedAmount, "4500", "4500")]
    [InlineData("10000", ScholarshipRuleKinds.Percentage, "100", "0")]
    [InlineData("9999.99", ScholarshipRuleKinds.Percentage, "15", "8499.99")]
    [InlineData("333.33", ScholarshipRuleKinds.Percentage, "50", "166.67")]
    [Trait("AC", "AC-003-02")]
    public void BenefitModalitiesComputeTheFeeAmount(string baseAmount, string? kind, string? value, string expected)
    {
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal(decimal.Parse(expected, culture), BenefitCalculator.Apply(decimal.Parse(baseAmount, culture), kind, value is null ? null : decimal.Parse(value, culture)));
    }

    [Fact]
    public void PolicyValidationRejectsInvalidConfigurations()
    {
        Assert.NotNull(LateChargeCalculator.Validate(true, -1, LateChargeModes.Fixed, 10m, null, null));
        Assert.NotNull(LateChargeCalculator.Validate(true, 0, LateChargeModes.Percentage, null, 0m, null));
        Assert.NotNull(LateChargeCalculator.Validate(true, 0, LateChargeModes.Progressive, null, null, [new(1, 5m), new(1, 6m)]));
        Assert.NotNull(LateChargeCalculator.Validate(true, 0, LateChargeModes.Fixed, 10.001m, null, null));
        Assert.Null(LateChargeCalculator.Validate(false, 0, null, null, null, null));
        Assert.Null(LateChargeCalculator.Validate(true, 5, LateChargeModes.Progressive, null, null, [new(1, 5m), new(11, 10m)]));
    }
}
