using CrestApps.OrchardCore.BusinessHours;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Projects.Core.Scheduling;
using CrestApps.OrchardCore.Projects.Models;
using Moq;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.Projects;

/// <summary>
/// The working hours of a project: its Business Hours schedule as it is, or the office week in the site's time zone.
/// </summary>
public sealed class ProjectCalendarResolverTests
{
    private static readonly HoursSchedule _nights = new()
    {
        TimeZoneId = "America/Chicago",
        Windows = [new HoursWindow { Day = DayOfWeek.Saturday, OpenMinute = 22 * 60, CloseMinute = 6 * 60 }],
        DateExceptions = [new HoursDateException { Date = new DateOnly(2026, 12, 26), Closed = true }],
    };

    // Open on one special day only, so a project would run out of working time.
    private static readonly HoursSchedule _oneDay = new()
    {
        TimeZoneId = "America/Chicago",
        DateExceptions = [new HoursDateException { Date = new DateOnly(2026, 12, 26), Closed = false, OpenMinute = 540, CloseMinute = 1020 }],
    };

    [Fact]
    public async Task ProjectWithASchedule_UsesItAsItIs()
    {
        // Arrange
        var resolver = Resolver();

        // Act
        var schedule = await resolver.GetAsync(new Project { HoursScheduleId = "nights" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Same(_nights, schedule);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown")]
    [InlineData("one-day")]
    public async Task ProjectWithoutAWorkingWeek_UsesTheOfficeWeekOfTheSite(string scheduleId)
    {
        // Arrange
        var resolver = Resolver();

        // Act
        var schedule = await resolver.GetAsync(new Project { HoursScheduleId = scheduleId }, TestContext.Current.CancellationToken);

        // Assert: Monday 7 December 2026 is worked from 09:00 to 17:00, the Sunday before it isn't.
        Assert.Equal("America/New_York", schedule.TimeZoneId);
        Assert.Equal((540, 1020), Assert.Single(HoursScheduleEvaluator.GetDayStretches(schedule, new DateOnly(2026, 12, 7))));
        Assert.Empty(HoursScheduleEvaluator.GetDayStretches(schedule, new DateOnly(2026, 12, 6)));
    }

    private static ProjectCalendarResolver Resolver()
    {
        var openHours = new Mock<IOpenHoursService>();
        openHours.Setup(service => service.FindScheduleAsync("nights", It.IsAny<CancellationToken>())).ReturnsAsync(_nights);
        openHours.Setup(service => service.FindScheduleAsync("one-day", It.IsAny<CancellationToken>())).ReturnsAsync(_oneDay);

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(new SiteSettings { TimeZoneId = "America/New_York" });

        return new ProjectCalendarResolver(openHours.Object, siteService.Object);
    }
}
