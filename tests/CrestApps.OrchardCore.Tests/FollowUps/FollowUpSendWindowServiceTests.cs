using CrestApps.OrchardCore.BusinessHours.Core.Services;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.FollowUps.Core.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.FollowUps;

/// <summary>
/// The send window with a business hours schedule: a step waits until both the time of day and the schedule are open.
/// </summary>
public sealed class FollowUpSendWindowServiceTests
{
    private const string TimeZoneId = "America/Los_Angeles";

    private static readonly FollowUpSendWindow _window = new()
    {
        From = TimeSpan.FromHours(10),
        To = TimeSpan.FromHours(16),
        HoursScheduleId = "weekdays",
    };

    [Fact]
    public async Task NextOpenUtc_WaitsForTheNextOpenDay_AndTheTimeOfDay()
    {
        // Arrange: Saturday 17 January 2026, 10:30 in Los Angeles; the business opens on Monday at 8:00.
        var service = Create([new TimeWindow(Utc(19, 16), Utc(20, 1))]);

        // Act
        var opens = await service.NextOpenUtcAsync(Utc(17, 18, 30), _window, TimeZoneId, TestContext.Current.CancellationToken);

        // Assert: Monday at 10:00, when the send window opens too.
        Assert.Equal(Utc(19, 18), opens);
    }

    [Fact]
    public async Task NextOpenUtc_IsNow_WhenBothAreOpen()
    {
        // Arrange
        var service = Create([new TimeWindow(Utc(16, 16), Utc(17, 1))]);

        // Act
        var opens = await service.NextOpenUtcAsync(Utc(16, 20), _window, TimeZoneId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(Utc(16, 20), opens);
    }

    [Fact]
    public async Task NextOpenUtc_UsesTheTimeOfDayAlone_WhenNoSourceKnowsTheSchedule()
    {
        // Arrange
        var service = Create((IReadOnlyList<TimeWindow>)null);

        // Act
        var opens = await service.NextOpenUtcAsync(Utc(17, 15), _window, TimeZoneId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(Utc(17, 18), opens);
    }

    [Fact]
    public async Task NextOpenUtc_IsNothing_WhenTheWindowNeverMeetsTheOpenHours()
    {
        // Arrange: the business opens from 17:00 to 18:00 on some day of each period; the window closes at 16:00.
        var openHours = new Mock<IOpenHoursService>();
        openHours
            .Setup(service => service.GetOpenWindowsAsync("weekdays", It.IsAny<DateTime>(), It.IsAny<DateTime>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, DateTime from, DateTime _, string _, CancellationToken _) => [new TimeWindow(from.Date.AddDays(2).AddHours(1), from.Date.AddDays(2).AddHours(2))]);
        var service = new FollowUpSendWindowService(Mock.Of<ISiteService>(), Mock.Of<IClock>(), [openHours.Object]);

        // Act
        DateTime? opens = await service.NextOpenUtcAsync(Utc(17, 15), _window, TimeZoneId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(opens);
    }

    [Fact]
    public async Task NextOpenUtc_IsNothing_WhenTheBusinessNeverOpens()
    {
        // Act
        DateTime? opens = await Create([]).NextOpenUtcAsync(Utc(17, 15), _window, TimeZoneId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(opens);
    }

    [Fact]
    public async Task NextOpenUtc_FindsAnOpeningThatIsMonthsAway()
    {
        // Arrange: the business is open at night, and once in May during the day.
        var opening = new DateTime(2026, 5, 20, 18, 0, 0, DateTimeKind.Utc);
        var openHours = new Mock<IOpenHoursService>();
        openHours
            .Setup(service => service.GetOpenWindowsAsync("weekdays", It.IsAny<DateTime>(), It.IsAny<DateTime>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((string _, DateTime from, DateTime to, string _, CancellationToken _) =>
            {
                var windows = new List<TimeWindow>();

                for (var day = from.Date; day < to; day = day.AddDays(1))
                {
                    windows.Add(new TimeWindow(day.AddHours(8), day.AddHours(9)));

                    if (day == opening.Date)
                    {
                        windows.Add(new TimeWindow(opening, opening.AddHours(1)));
                    }
                }

                return [.. windows.Where(window => window.EndUtc > from && window.StartUtc < to)];
            });
        var service = new FollowUpSendWindowService(Mock.Of<ISiteService>(), Mock.Of<IClock>(), [openHours.Object]);

        // Act
        DateTime? opens = await service.NextOpenUtcAsync(Utc(17, 15), _window, TimeZoneId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(opening, opens);
    }

    [Fact]
    public async Task NextOpenUtc_ReadsTheBusinessHoursInTheirOwnTimeZone_AndTheTimeOfDayInTheSites()
    {
        // Arrange: a New York office, open from 9:00 to 17:00 on weekdays and closed on Monday 19 January, for a site in Los
        // Angeles that sends from 9:00 to 17:00 there.
        var service = Create(new HoursSchedule
        {
            TimeZoneId = "America/New_York",
            Windows = [.. new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday }
                .Select(day => new HoursWindow { Day = day, OpenMinute = 9 * 60, CloseMinute = 17 * 60 })],
            DateExceptions = [new HoursDateException { Date = new DateOnly(2026, 1, 19), Name = "Martin Luther King Jr. Day", Closed = true }],
        });
        var window = new FollowUpSendWindow { From = TimeSpan.FromHours(9), To = TimeSpan.FromHours(17), HoursScheduleId = "office" };

        // Act: Friday 16 January at 11:00 in Los Angeles, then at 15:00, when it is 18:00 in New York.
        var whileOpen = await service.NextOpenUtcAsync(Utc(16, 19), window, TimeZoneId, TestContext.Current.CancellationToken);
        var afterClosing = await service.NextOpenUtcAsync(Utc(16, 23), window, TimeZoneId, TestContext.Current.CancellationToken);

        // Assert: Tuesday at 9:00 in Los Angeles, when New York has been open for three hours.
        Assert.Equal(Utc(16, 19), whileOpen);
        Assert.Equal(Utc(20, 17), afterClosing);
    }

    [Fact]
    public async Task NextOpenUtc_ReadsAHolidayInTheTimeZoneOfTheBusinessHours()
    {
        // Arrange: an office in Tokyo that is always open, except on Tuesday 20 January.
        var service = Create(new HoursSchedule
        {
            TimeZoneId = "Asia/Tokyo",
            Windows = [.. Enum.GetValues<DayOfWeek>().Select(day => new HoursWindow { Day = day })],
            DateExceptions = [new HoursDateException { Date = new DateOnly(2026, 1, 20), Closed = true }],
        });

        // Act: noon on Monday in Los Angeles, which is 5:00 on Tuesday in Tokyo.
        var opens = await service.NextOpenUtcAsync(Utc(19, 20), new FollowUpSendWindow { HoursScheduleId = "office" }, TimeZoneId, TestContext.Current.CancellationToken);

        // Assert: when Tuesday ends in Tokyo.
        Assert.Equal(Utc(20, 15), opens);
    }

    private static DateTime Utc(int day, int hour, int minute = 0)
        => new(2026, 1, day, hour, minute, 0, DateTimeKind.Utc);

    // The real business hours, with one schedule.
    private static FollowUpSendWindowService Create(HoursSchedule schedule)
    {
        var source = new Mock<IHoursScheduleSource>();
        source.Setup(value => value.FindAsync("office", It.IsAny<CancellationToken>())).ReturnsAsync(schedule);

        return new FollowUpSendWindowService(Mock.Of<ISiteService>(), Mock.Of<IClock>(), [new DefaultOpenHoursService([source.Object])]);
    }

    private static FollowUpSendWindowService Create(IReadOnlyList<TimeWindow> openWindows)
    {
        var openHours = new Mock<IOpenHoursService>();
        openHours
            .Setup(service => service.GetOpenWindowsAsync("weekdays", It.IsAny<DateTime>(), It.IsAny<DateTime>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(openWindows);

        return new FollowUpSendWindowService(Mock.Of<ISiteService>(), Mock.Of<IClock>(), [openHours.Object]);
    }
}
