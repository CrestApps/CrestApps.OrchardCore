using CrestApps.OrchardCore.Reports.Designer;

namespace CrestApps.OrchardCore.Tests.Modules.Reports.Designer;

public sealed class ReportRelativeDatesTests
{
    // A Thursday in the middle of the second quarter.
    private static readonly DateOnly _today = new(2026, 5, 14);

    [Theory]
    [InlineData("this:day", "2026-05-14", "2026-05-14")]
    [InlineData("previous:day", "2026-05-13", "2026-05-13")]
    [InlineData("next:day", "2026-05-15", "2026-05-15")]
    [InlineData("this:week", "2026-05-11", "2026-05-17")]
    [InlineData("previous:week", "2026-05-04", "2026-05-10")]
    [InlineData("todate:week", "2026-05-11", "2026-05-14")]
    [InlineData("this:month", "2026-05-01", "2026-05-31")]
    [InlineData("previous:month", "2026-04-01", "2026-04-30")]
    [InlineData("todate:month", "2026-05-01", "2026-05-14")]
    [InlineData("last:3:month", "2026-03-01", "2026-05-31")]
    [InlineData("next:2:month", "2026-06-01", "2026-07-31")]
    [InlineData("this:quarter", "2026-04-01", "2026-06-30")]
    [InlineData("previous:quarter", "2026-01-01", "2026-03-31")]
    [InlineData("todate:quarter", "2026-04-01", "2026-05-14")]
    [InlineData("this:year", "2026-01-01", "2026-12-31")]
    [InlineData("previous:year", "2025-01-01", "2025-12-31")]
    [InlineData("todate:year", "2026-01-01", "2026-05-14")]
    [InlineData("last:6:week", "2026-04-06", "2026-05-17")]
    [InlineData("LAST:2:Quarter", "2026-01-01", "2026-06-30")]
    public void ToRangeValues_ResolvesThePeriodAroundToday(string token, string firstDay, string lastDay)
    {
        // Act
        var values = ReportRelativeDates.ToRangeValues(token, _today, DayOfWeek.Monday);

        // Assert
        Assert.Equal([firstDay, lastDay], values);
    }

    [Fact]
    public void ToRangeValues_WeeksStartOnTheGivenDay()
    {
        // Act
        var values = ReportRelativeDates.ToRangeValues("this:week", _today, DayOfWeek.Sunday);

        // Assert
        Assert.Equal(["2026-05-10", "2026-05-16"], values);
    }

    [Fact]
    public void ToRangeValues_PreviousQuarterInJanuary_IsTheLastQuarterOfLastYear()
    {
        // Act
        var values = ReportRelativeDates.ToRangeValues("previous:quarter", new DateOnly(2026, 1, 5), DayOfWeek.Monday);

        // Assert
        Assert.Equal(["2025-10-01", "2025-12-31"], values);
    }

    [Theory]
    [InlineData("30")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("this")]
    [InlineData("this:decade")]
    [InlineData("todate:day")]
    [InlineData("last:0:month")]
    [InlineData("last:-1:month")]
    [InlineData("last:1001:day")]
    [InlineData("previous:2:month")]
    [InlineData("last:3:month:extra")]
    public void IsPeriod_RejectsAnythingButAPeriodToken(string value)
    {
        // Act & Assert
        Assert.False(ReportRelativeDates.IsPeriod(value));
        Assert.Null(ReportRelativeDates.ToRangeValues(value, _today, DayOfWeek.Monday));
    }

    [Fact]
    public void TryResolve_FarPeriods_AreClampedToTheCalendar()
    {
        // Act
        var resolved = ReportRelativeDates.TryResolve("last:1000:year", new DateOnly(500, 6, 1), DayOfWeek.Monday, out var firstDay, out var lastDay);

        // Assert
        Assert.True(resolved);
        Assert.Equal(DateOnly.MinValue, firstDay);
        Assert.Equal(new DateOnly(500, 12, 31), lastDay);
    }
}
