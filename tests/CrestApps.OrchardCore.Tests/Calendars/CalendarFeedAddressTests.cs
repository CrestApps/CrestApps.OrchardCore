using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;

namespace CrestApps.OrchardCore.Tests.Calendars;

/// <summary>
/// Pins what the subscription address page moved into <see cref="CalendarFeedAddress"/>: a new address is a fresh random
/// token, and removing the address clears it.
/// </summary>
public sealed class CalendarFeedAddressTests
{
    /// <summary>
    /// Making a new address replaces the old token with 24 random bytes written as 48 lower-case hex characters.
    /// </summary>
    [Fact]
    public void Reset_MakesANewLowerCaseHexToken()
    {
        // Arrange
        var calendar = new Calendar { FeedToken = "old-token" };

        // Act
        CalendarFeedAddress.Reset(calendar, remove: false);
        var first = calendar.FeedToken;
        CalendarFeedAddress.Reset(calendar, remove: false);
        var second = calendar.FeedToken;

        // Assert
        Assert.Matches("^[0-9a-f]{48}$", first);
        Assert.Matches("^[0-9a-f]{48}$", second);
        Assert.NotEqual("old-token", first);
        Assert.NotEqual(first, second);
    }

    /// <summary>
    /// Removing the address clears the token, so the old address stops working.
    /// </summary>
    [Fact]
    public void Reset_Remove_ClearsTheToken()
    {
        // Arrange
        var calendar = new Calendar { FeedToken = "old-token" };

        // Act
        CalendarFeedAddress.Reset(calendar, remove: true);

        // Assert
        Assert.Null(calendar.FeedToken);
    }
}
