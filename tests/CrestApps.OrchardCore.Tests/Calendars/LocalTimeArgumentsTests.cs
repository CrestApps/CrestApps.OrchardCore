using CrestApps.OrchardCore.Calendars;
using Moq;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tests.Calendars;

/// <summary>
/// <see cref="LocalTimeArguments.ReadPastAsync"/> reads a time entered in the site's time zone, as the admin forms take
/// it, converts it to UTC, refuses a time in the future or text that is not a time, and treats a blank as not given.
/// </summary>
public sealed class LocalTimeArgumentsTests
{
    private static readonly DateTime _now = new(2026, 11, 20, 17, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData("2026-11-12T09:30", 2026, 11, 12, 14, 30)]
    [InlineData("2026-11-12 09:30", 2026, 11, 12, 14, 30)]
    [InlineData("2026-11-12T09:30:00", 2026, 11, 12, 14, 30)]
    [InlineData("2026-11-12", 2026, 11, 12, 5, 0)]
    [InlineData("2026-07-01T09:30", 2026, 7, 1, 13, 30)]
    public async Task ReadPast_ConvertsATimeInTheSitesTimeZone_ToUtc(string text, int year, int month, int day, int hour, int minute)
    {
        // Act
        var (utc, error) = await LocalTimeArguments.ReadPastAsync(NewYork(), Clock(), text, "Nothing was recorded", "receivedAt", "the time the payment was received");

        // Assert
        Assert.Null(error);
        Assert.Equal(new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Utc), utc);
        Assert.Equal(DateTimeKind.Utc, utc.Value.Kind);
    }

    [Fact]
    public async Task ReadPast_RefusesATimeInTheFuture_AndTextThatIsNotATime()
    {
        // Act
        var (_, future) = await LocalTimeArguments.ReadPastAsync(NewYork(), Clock(), "2026-11-20T12:30", "Nothing was recorded", "receivedAt", "the time the payment was received");
        var (_, notATime) = await LocalTimeArguments.ReadPastAsync(NewYork(), Clock(), "last Tuesday", "Nothing was recorded", "receivedAt", "the time the payment was received");

        // Assert
        Assert.Equal("Nothing was recorded: the time the payment was received can't be in the future.", future);
        Assert.Equal("Nothing was recorded: give receivedAt as yyyy-MM-ddTHH:mm in the site's time zone.", notATime);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public async Task ReadPast_TreatsABlankAsNotGiven(string text)
    {
        // Act
        var (utc, error) = await LocalTimeArguments.ReadPastAsync(NewYork(), Clock(), text, "Nothing was recorded", "receivedAt", "the time the payment was received");

        // Assert
        Assert.Null(utc);
        Assert.Null(error);
    }

    // A model writes "6pm" as 18:00, with a Z as often as not.
    [Theory]
    [InlineData("2027-01-15T18:00", "2027-01-15T23:00:00")]
    [InlineData("2027-01-15T18:00:00Z", "2027-01-15T23:00:00")]
    [InlineData("2027-01-15T18:00:00.000Z", "2027-01-15T23:00:00")]
    [InlineData("2027-01-15T18:00:00+00:00", "2027-01-15T23:00:00")]
    [InlineData(" 2027-07-15 18:00:00 ", "2027-07-15T22:00:00")]
    [InlineData("2027-01-15", "2027-01-15T05:00:00")]
    [InlineData("2027-01-15T18:00:00-05:00", "2027-01-15T23:00:00")]
    [InlineData("2027-01-15T18:00:00-08:00", "2027-01-16T02:00:00")]
    [InlineData("2027-01-15T18:00+0530", "2027-01-15T12:30:00")]
    [InlineData("2027-03-14T02:30", "2027-03-14T07:30:00")]
    [InlineData("January 15 2027 at 6pm", null)]
    [InlineData("2027-01-15T18:00-east", null)]
    [InlineData("0001-01-01T00:00:00Z", null)]
    [InlineData("18:00", null)]
    [InlineData("Z", null)]
    [InlineData(null, null)]
    public async Task Read_TakesTheTimeAsLocal_UnlessItSaysHowFarFromUtcItIs(string text, string expected)
    {
        // Act
        var utc = await LocalTimeArguments.ReadAsync(NewYork(), text);

        // Assert
        Assert.Equal(expected, utc?.ToString("yyyy-MM-ddTHH:mm:ss", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(expected is null ? null : DateTimeKind.Utc, utc?.Kind);
    }

    private static ILocalClock NewYork()
    {
        var localClock = new Mock<ILocalClock>();
        localClock.Setup(clock => clock.GetLocalTimeZoneAsync()).ReturnsAsync(Mock.Of<ITimeZone>(zone => zone.TimeZoneId == "America/New_York"));

        return localClock.Object;
    }

    private static IClock Clock()
        => Mock.Of<IClock>(clock => clock.UtcNow == _now);
}
