using System.Text.Json;
using CrestApps.OrchardCore.ContactCenter.AI;
using CrestApps.OrchardCore.ContactCenter.Reports.Services;

namespace CrestApps.OrchardCore.Tests.Modules.ContactCenter.AI;

/// <summary>
/// The tools write every time in the time zone of the person who asks, never in UTC.
/// </summary>
public sealed class ToolClockTests
{
    private static readonly ToolClock _times = ContactCenterToolHost.Times;

    [Theory]
    [InlineData(DateTimeKind.Unspecified)]
    [InlineData(DateTimeKind.Utc)]
    public void Format_WhenTheTimeIsStored_WritesItInThePersonsTimeZone(DateTimeKind kind)
    {
        // Arrange: a time read from an index row has no kind. Taking it for local time moves it by the server's offset,
        // which shows on any server whose clock is not on UTC.
        var stored = new DateTime(2026, 11, 6, 18, 0, 0, kind);

        // Act
        var text = _times.Format(stored);

        // Assert
        Assert.Equal("2026-11-06 13:00:00", text);
    }

    [Fact]
    public void Format_WhenTheTimeIsTheServersLocalTime_ReadsTheSameInstant()
    {
        // Arrange
        var local = new DateTime(2026, 11, 6, 18, 0, 0, DateTimeKind.Utc).ToLocalTime();

        // Act
        var text = _times.Format(local);

        // Assert
        Assert.Equal("2026-11-06 13:00:00", text);
    }

    [Fact]
    public void Format_AcrossADaylightSavingChange_UsesTheOffsetOfTheDay()
    {
        // Act
        var summer = _times.Format(new DateTime(2026, 7, 1, 18, 0, 0, DateTimeKind.Utc));

        // Assert
        Assert.Equal("2026-07-01 14:00:00", summer);
    }

    [Fact]
    public void Format_WhenThereIsNoTime_WritesNothing()
    {
        // Act & Assert
        Assert.Null(_times.Format(null));
        Assert.Null(_times.Format(default(DateTime)));
    }

    [Fact]
    public void JsonOptions_WriteEveryTimeOfAResultWithItsOffsetAndWithoutTheUtcName()
    {
        // Arrange: a record handed over as it was read, which is how a UTC time reached the model before.
        var result = new
        {
            sinceUtc = new DateTime(2026, 11, 6, 18, 0, 0, DateTimeKind.Unspecified),
            endedUtc = (DateTime?)null,
            Reservation = new AgentReservation("res-1", "act-1", "q-1", "Pending", ContactCenterToolHost.Now, default),
        };

        // Act
        var json = JsonSerializer.Serialize(result, _times.JsonOptions);

        // Assert
        Assert.Equal(
            """{"since":"2026-11-06T13:00:00-05:00","reservation":{"reservationId":"res-1","activityId":"act-1","queueId":"q-1","status":"Pending","created":"2026-11-06T13:00:00-05:00","expires":null}}""",
            json);
    }

    [Fact]
    public void ToLocal_WhenTheZoneIsUnknown_FallsBackToUtc()
    {
        // Arrange
        var times = new ToolClock(ReportTimeZone.FromId("Nowhere/Nothing"));

        // Act & Assert
        Assert.Equal("UTC", times.TimeZone);
        Assert.Equal("2026-11-06 18:00:00", times.Format(ContactCenterToolHost.Now));
    }
}
