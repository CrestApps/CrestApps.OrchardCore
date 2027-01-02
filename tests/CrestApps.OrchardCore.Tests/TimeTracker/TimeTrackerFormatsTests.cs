using System.Globalization;
using CrestApps.OrchardCore.TimeTracker.Core.Services;

namespace CrestApps.OrchardCore.Tests.TimeTracker;

/// <summary>
/// Every time page writes hours and times of day one way: decimal hours and the culture's short time.
/// </summary>
public sealed class TimeTrackerFormatsTests
{
    private static readonly CultureInfo _us = CultureInfo.GetCultureInfo("en-US");

    [Fact]
    public void Hours_AreDecimal()
    {
        Assert.Equal("7.50", TimeTrackerFormats.Hours(450, _us));
        Assert.Equal("0.00", TimeTrackerFormats.Hours(0, _us));
        Assert.Equal("1.00", TimeTrackerFormats.Hours(59.6m, _us));
    }

    [Fact]
    public void Times_FollowTheCulture()
    {
        var local = new DateTime(2026, 12, 15, 9, 5, 0);

        Assert.Equal(local.ToString("t", _us), TimeTrackerFormats.Time(local, _us));
        Assert.Equal("09:05", TimeTrackerFormats.Time(local, CultureInfo.InvariantCulture));
        Assert.Equal($"Tue 15 Dec, {local.ToString("t", _us)}", TimeTrackerFormats.DayAndTime(local, _us));
    }
}
