using CrestApps.OrchardCore.Calendars;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Calendars;

/// <summary>
/// <see cref="LocalClockExtensions.ReadTimeAsync"/> takes a time without an offset as the user's local time, and one with
/// an offset or a Z as the instant it names, whatever time zone the server runs in.
/// </summary>
public sealed class LocalClockReadTimeTests
{
    [Theory]
    [InlineData("2026-12-20T09:00", 9, 14)]
    [InlineData("2026-12-20 09:00:00", 9, 14)]
    [InlineData("2026-12-20T14:00:00Z", 9, 14)]
    [InlineData("2026-12-20T06:00:00-08:00", 9, 14)]
    [InlineData("2026-12-20T15:00+0100", 9, 14)]
    [InlineData("2026-12-20", 0, 5)]
    public async Task ReadTime_ReturnsTheLocalTimeAndUtc(string text, int localHour, int utcHour)
    {
        // Act
        var time = await NewYork().ReadTimeAsync(text);

        // Assert
        Assert.Equal(new DateTime(2026, 12, 20, localHour, 0, 0), time.Value.Local);
        Assert.Equal(new DateTime(2026, 12, 20, utcHour, 0, 0), time.Value.Utc);
        Assert.Equal(DateTimeKind.Unspecified, time.Value.Local.Kind);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("next Tuesday")]
    public async Task ReadTime_ReturnsNull_WhenTheTextIsNotADate(string text)
        => Assert.Null(await NewYork().ReadTimeAsync(text));

    private static ILocalClock NewYork()
    {
        var zone = TimeZoneInfo.FindSystemTimeZoneById("America/New_York");
        var localClock = new Mock<ILocalClock>();

        localClock.Setup(clock => clock.GetLocalTimeZoneAsync()).ReturnsAsync(Mock.Of<ITimeZone>(value => value.TimeZoneId == "America/New_York"));
        localClock.Setup(clock => clock.ConvertToLocalAsync(It.IsAny<DateTimeOffset>())).ReturnsAsync((DateTimeOffset instant) => TimeZoneInfo.ConvertTime(instant, zone));

        return localClock.Object;
    }
}
