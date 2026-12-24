using CrestApps.OrchardCore.Scheduling.Services;

namespace CrestApps.OrchardCore.Tests.Scheduling;

/// <summary>
/// Pins how the Waitlist page adds a customer by hand, moved into <see cref="WaitlistEntryRules"/>: whole days in the site's
/// time zone, the customer's details trimmed, and no entry when the name is missing or the days can't be read or are the
/// wrong way round.
/// </summary>
public sealed class WaitlistEntryRulesTests
{
    private static readonly DateTime _now = new(2026, 11, 2, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// The entry runs from the start of the first day to the end of the last day in the site's time zone, with the
    /// customer's details trimmed.
    /// </summary>
    [Fact]
    public void NewEntry_CoversWholeDaysInTheSiteTimeZone()
    {
        // Arrange

        // Act
        var entry = WaitlistEntryRules.NewEntry("type-1", "2026-12-01", "2026-12-03", " Ada Lovelace ", " ada@example.com ", " 555-0100 ", "Europe/Paris", _now);

        // Assert
        Assert.Equal("type-1", entry.AppointmentTypeId);
        Assert.Equal(new DateTime(2026, 11, 30, 23, 0, 0, DateTimeKind.Utc), entry.FromUtc);
        Assert.Equal(new DateTime(2026, 12, 3, 23, 0, 0, DateTimeKind.Utc), entry.ToUtc);
        Assert.Equal("Ada Lovelace", entry.CustomerName);
        Assert.Equal("ada@example.com", entry.CustomerEmail);
        Assert.Equal("555-0100", entry.CustomerPhone);
        Assert.Equal(_now, entry.CreatedUtc);
    }

    /// <summary>
    /// One day is enough, and a missing email or phone stays missing.
    /// </summary>
    [Fact]
    public void NewEntry_OneDayWithoutContactDetails_IsAccepted()
    {
        // Arrange

        // Act
        var entry = WaitlistEntryRules.NewEntry("type-1", "2026-12-01", "2026-12-01", "Ada", null, null, "UTC", _now);

        // Assert
        Assert.Equal(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), entry.FromUtc);
        Assert.Equal(new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc), entry.ToUtc);
        Assert.Null(entry.CustomerEmail);
        Assert.Null(entry.CustomerPhone);
    }

    /// <summary>
    /// A missing name, a day that can't be read, or a last day before the first gives no entry, so nothing is saved.
    /// </summary>
    [Theory]
    [InlineData(" ", "2026-12-01", "2026-12-03")]
    [InlineData(null, "2026-12-01", "2026-12-03")]
    [InlineData("Ada", "12/01/2026", "2026-12-03")]
    [InlineData("Ada", "2026-12-01", "")]
    [InlineData("Ada", "2026-12-03", "2026-12-01")]
    public void NewEntry_BadInput_GivesNoEntry(string name, string from, string to)
    {
        // Arrange

        // Act
        var entry = WaitlistEntryRules.NewEntry("type-1", from, to, name, "ada@example.com", null, "UTC", _now);

        // Assert
        Assert.Null(entry);
    }
}
