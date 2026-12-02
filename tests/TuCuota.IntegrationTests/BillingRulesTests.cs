using TuCuota.Modules.Billing.Services;

namespace TuCuota.IntegrationTests;

public sealed class BillingRulesTests
{
    [Theory]
    [InlineData(2027, 2, 31, 28)]
    [InlineData(2028, 2, 31, 29)]
    [InlineData(2027, 4, 31, 30)]
    [InlineData(2027, 1, 31, 31)]
    public void ConfiguredDayThatDoesNotExistUsesLastCalendarDay(int year, int month, int configuredDay, int expectedDay)
    {
        var result = BillingCalendar.DateInMonth(year, month, configuredDay);
        Assert.Equal(new DateOnly(year, month, expectedDay), result);
    }

    [Fact]
    public void ValidConfiguredDayIsPreserved()
    {
        Assert.Equal(new DateOnly(2027, 2, 10), BillingCalendar.DateInMonth(2027, 2, 10));
    }
}
