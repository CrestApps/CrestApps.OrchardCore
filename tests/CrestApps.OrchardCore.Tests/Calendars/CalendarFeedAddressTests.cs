using CrestApps.OrchardCore.Calendars.Core.Services;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using Microsoft.AspNetCore.DataProtection;

namespace CrestApps.OrchardCore.Tests.Calendars;

/// <summary>
/// Pins what the subscription address page moved into <see cref="CalendarFeedAddress"/>: a new address is a fresh random
/// token stored only as its hash and protected, and removing the address clears it.
/// </summary>
public sealed class CalendarFeedAddressTests
{
    private static readonly IDataProtectionProvider _dataProtection = new EphemeralDataProtectionProvider();

    /// <summary>
    /// Making a new address replaces the old token with a new random one, kept only as its hash and protected.
    /// </summary>
    [Fact]
    public void Reset_MakesANewToken_AndStoresOnlyItsHashAndAProtectedCopy()
    {
        // Arrange
        var calendar = new Calendar { FeedToken = "old-token" };

        // Act
        CalendarFeedAddress.Reset(calendar, remove: false, _dataProtection);
        var first = CalendarFeedTokens.Read(calendar, _dataProtection);
        var firstHash = calendar.FeedTokenHash;
        CalendarFeedAddress.Reset(calendar, remove: false, _dataProtection);
        var second = CalendarFeedTokens.Read(calendar, _dataProtection);

        // Assert
        Assert.Null(calendar.FeedToken);
        Assert.False(string.IsNullOrEmpty(first));
        Assert.False(string.IsNullOrEmpty(second));
        Assert.NotEqual("old-token", first);
        Assert.NotEqual(first, second);
        Assert.NotEqual(firstHash, calendar.FeedTokenHash);
        Assert.DoesNotContain(second, calendar.ProtectedFeedToken, StringComparison.Ordinal);
    }

    /// <summary>
    /// Removing the address clears the token, so the old address stops working.
    /// </summary>
    [Fact]
    public void Reset_Remove_ClearsTheToken()
    {
        // Arrange
        var calendar = new Calendar { FeedToken = "old-token", FeedTokenHash = "old-hash", ProtectedFeedToken = "old-protected" };

        // Act
        CalendarFeedAddress.Reset(calendar, remove: true, _dataProtection);

        // Assert
        Assert.Null(calendar.FeedToken);
        Assert.Null(calendar.FeedTokenHash);
        Assert.Null(calendar.ProtectedFeedToken);
    }
}
