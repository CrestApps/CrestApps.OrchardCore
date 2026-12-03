using CrestApps.Core;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Calendars.Core.External;
using CrestApps.OrchardCore.Calendars.Models;
using CrestApps.OrchardCore.Calendars.Services;
using Moq;

namespace CrestApps.OrchardCore.Tests.Calendars;

/// <summary>
/// Pins what a calendar's Subscription card moved into <see cref="CalendarSubscriptionRules"/>: which addresses it accepts,
/// which calendars can subscribe, and how a saved subscription is stored.
/// </summary>
public sealed class CalendarSubscriptionRulesTests
{
    private static readonly DateTime _lastAttempt = new(2026, 11, 2, 9, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Only https://, http:// and webcal:// addresses are accepted, in any case.
    /// </summary>
    [Theory]
    [InlineData("https://example.com/cal.ics", true)]
    [InlineData("HTTP://example.com/cal.ics", true)]
    [InlineData("webcal://example.com/cal.ics", true)]
    [InlineData("ftp://example.com/cal.ics", false)]
    [InlineData("example.com/cal.ics", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void HasAllowedScheme_AcceptsOnlyWebAddresses(string url, bool expected)
    {
        // Arrange

        // Act
        var allowed = CalendarSubscriptionRules.HasAllowedScheme(url);

        // Assert
        Assert.Equal(expected, allowed);
    }

    /// <summary>
    /// A calendar can subscribe only when no module manages it and its type allows external sync.
    /// </summary>
    [Fact]
    public void Supports_NeedsAnUnmanagedCalendarOfASyncingType()
    {
        // Arrange
        var typeManager = new Mock<ICalendarTypeManager>();
        typeManager.Setup(types => types.FindType("syncing")).Returns(new CalendarTypeDescriptor("syncing"));
        typeManager.Setup(types => types.FindType("local")).Returns(new CalendarTypeDescriptor("local") { Capabilities = CalendarCapabilities.All & ~CalendarCapabilities.ExternalSync });

        // Act
        var syncing = CalendarSubscriptionRules.Supports(new Calendar { Type = "syncing" }, typeManager.Object);
        var managed = CalendarSubscriptionRules.Supports(new Calendar { Type = "syncing", Source = "Bookings" }, typeManager.Object);
        var local = CalendarSubscriptionRules.Supports(new Calendar { Type = "local" }, typeManager.Object);
        var unknown = CalendarSubscriptionRules.Supports(new Calendar { Type = "unknown" }, typeManager.Object);

        // Assert
        Assert.True(syncing);
        Assert.False(managed);
        Assert.False(local);
        Assert.False(unknown);
    }

    /// <summary>
    /// A new address starts the synchronization over: the last attempt, the failures, the sync token and the pending
    /// deletes are cleared.
    /// </summary>
    [Fact]
    public void Apply_NewAddress_StartsTheSynchronizationOver()
    {
        // Arrange
        var calendar = CalendarWith(SyncedSubscription("ics", "https://example.com/old.ics"));

        // Act
        var subscription = CalendarSubscriptionRules.Apply(calendar, "ics", Provider(configured: true).Object, "https://example.com/new.ics", 60, false, CalendarSyncConflictPolicy.ExternalWins, true);

        // Assert
        Assert.Equal("https://example.com/new.ics", subscription.Url);
        Assert.Null(subscription.LastAttemptUtc);
        Assert.Equal(0, subscription.Failures);
        Assert.Null(subscription.SyncToken);
        Assert.Empty(subscription.PendingDeletes);
    }

    /// <summary>
    /// Another provider starts the synchronization over too.
    /// </summary>
    [Fact]
    public void Apply_NewProvider_StartsTheSynchronizationOver()
    {
        // Arrange
        var calendar = CalendarWith(SyncedSubscription("ics", "https://example.com/cal.ics"));

        // Act
        var subscription = CalendarSubscriptionRules.Apply(calendar, "google", Provider(configured: true).Object, "https://example.com/cal.ics", 60, false, CalendarSyncConflictPolicy.ExternalWins, true);

        // Assert
        Assert.Equal("google", subscription.Provider);
        Assert.Null(subscription.SyncToken);
        Assert.Empty(subscription.PendingDeletes);
    }

    /// <summary>
    /// Saving the same address and provider (in another case) keeps the synchronization where it was.
    /// </summary>
    [Fact]
    public void Apply_SameAddressAndProvider_KeepsTheSynchronizationState()
    {
        // Arrange
        var calendar = CalendarWith(SyncedSubscription("ics", "https://example.com/cal.ics"));

        // Act
        var subscription = CalendarSubscriptionRules.Apply(calendar, "ICS", Provider(configured: true).Object, "https://example.com/cal.ics", 60, false, CalendarSyncConflictPolicy.ExternalWins, true);

        // Assert
        Assert.Equal(_lastAttempt, subscription.LastAttemptUtc);
        Assert.Equal(2, subscription.Failures);
        Assert.Equal("token", subscription.SyncToken);
        Assert.Single(subscription.PendingDeletes);
    }

    /// <summary>
    /// The time between synchronizations is kept between 5 minutes and a week.
    /// </summary>
    [Theory]
    [InlineData(1, 5)]
    [InlineData(5, 5)]
    [InlineData(90, 90)]
    [InlineData(10080, 10080)]
    [InlineData(50000, 10080)]
    public void Apply_ClampsTheInterval(int entered, int stored)
    {
        // Arrange
        var calendar = new Calendar();

        // Act
        var subscription = CalendarSubscriptionRules.Apply(calendar, "ics", Provider(configured: true).Object, "https://example.com/cal.ics", entered, false, CalendarSyncConflictPolicy.ExternalWins, true);

        // Assert
        Assert.Equal(stored, subscription.IntervalMinutes);
    }

    /// <summary>
    /// Two-way sync is kept only with a provider that can write back.
    /// </summary>
    [Fact]
    public void Apply_TwoWay_NeedsAWritableProvider()
    {
        // Arrange
        var readOnly = new Calendar();
        var writable = new Calendar();
        var writableProvider = new Mock<IWritableCalendarProvider>();
        writableProvider.Setup(provider => provider.IsConfigured(It.IsAny<Calendar>(), It.IsAny<CalendarSubscription>())).Returns(true);

        // Act
        var readOnlySubscription = CalendarSubscriptionRules.Apply(readOnly, "ics", Provider(configured: true).Object, "https://example.com/cal.ics", 60, true, CalendarSyncConflictPolicy.LocalWins, true);
        var writableSubscription = CalendarSubscriptionRules.Apply(writable, "google", writableProvider.Object, null, 60, true, CalendarSyncConflictPolicy.LocalWins, true);

        // Assert
        Assert.False(readOnlySubscription.TwoWay);
        Assert.True(writableSubscription.TwoWay);
        Assert.Equal(CalendarSyncConflictPolicy.LocalWins, writableSubscription.ConflictPolicy);
    }

    /// <summary>
    /// The subscription runs only when it is turned on and its provider is available and configured.
    /// </summary>
    [Fact]
    public void Apply_Enabled_NeedsAConfiguredProvider()
    {
        // Arrange

        // Act
        var configured = CalendarSubscriptionRules.Apply(new Calendar(), "ics", Provider(configured: true).Object, "https://example.com/cal.ics", 60, false, CalendarSyncConflictPolicy.ExternalWins, true);
        var notConfigured = CalendarSubscriptionRules.Apply(new Calendar(), "ics", Provider(configured: false).Object, "https://example.com/cal.ics", 60, false, CalendarSyncConflictPolicy.ExternalWins, true);
        var missing = CalendarSubscriptionRules.Apply(new Calendar(), "gone", null, "https://example.com/cal.ics", 60, false, CalendarSyncConflictPolicy.ExternalWins, true);
        var turnedOff = CalendarSubscriptionRules.Apply(new Calendar(), "ics", Provider(configured: true).Object, "https://example.com/cal.ics", 60, false, CalendarSyncConflictPolicy.ExternalWins, false);

        // Assert
        Assert.True(configured.Enabled);
        Assert.False(notConfigured.Enabled);
        Assert.False(missing.Enabled);
        Assert.False(turnedOff.Enabled);
    }

    /// <summary>
    /// Saving again says the account was reconnected: the flag, the last attempt and the failures are cleared.
    /// </summary>
    [Fact]
    public void Apply_NeedsReconnect_IsClearedBySaving()
    {
        // Arrange
        var stored = SyncedSubscription("ics", "https://example.com/cal.ics");
        stored.NeedsReconnect = true;
        var calendar = CalendarWith(stored);

        // Act
        var subscription = CalendarSubscriptionRules.Apply(calendar, "ics", Provider(configured: true).Object, "https://example.com/cal.ics", 60, false, CalendarSyncConflictPolicy.ExternalWins, true);

        // Assert
        Assert.False(subscription.NeedsReconnect);
        Assert.Null(subscription.LastAttemptUtc);
        Assert.Equal(0, subscription.Failures);
        Assert.Equal("token", subscription.SyncToken);
    }

    /// <summary>
    /// An empty address is stored as none, and the subscription is put on the calendar.
    /// </summary>
    [Fact]
    public void Apply_StoresTheSubscriptionOnTheCalendar()
    {
        // Arrange
        var calendar = new Calendar();

        // Act
        CalendarSubscriptionRules.Apply(calendar, "google", Provider(configured: true).Object, string.Empty, 30, false, CalendarSyncConflictPolicy.ExternalWins, true);

        // Assert
        Assert.True(calendar.TryGet<CalendarSubscription>(out var stored));
        Assert.Equal("google", stored.Provider);
        Assert.Null(stored.Url);
        Assert.Equal(30, stored.IntervalMinutes);
        Assert.True(stored.Enabled);
    }

    private static Calendar CalendarWith(CalendarSubscription subscription)
    {
        var calendar = new Calendar();
        calendar.Put(subscription);

        return calendar;
    }

    private static CalendarSubscription SyncedSubscription(string provider, string url)
    {
        var subscription = new CalendarSubscription
        {
            Provider = provider,
            Url = url,
            LastAttemptUtc = _lastAttempt,
            Failures = 2,
            SyncToken = "token",
        };
        subscription.PendingDeletes.Add(new CalendarProviderMapping());

        return subscription;
    }

    private static Mock<ICalendarProvider> Provider(bool configured)
    {
        var provider = new Mock<ICalendarProvider>();
        provider.Setup(item => item.IsConfigured(It.IsAny<Calendar>(), It.IsAny<CalendarSubscription>())).Returns(configured);

        return provider;
    }
}
