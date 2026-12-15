using System.Globalization;
using System.Text.RegularExpressions;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Calendars;

/// <summary>
/// Converts the times people enter in the site's time zone to UTC without failing on a daylight-saving change.
/// </summary>
public static partial class LocalClockExtensions
{
    /// <summary>
    /// Converts a wall-clock time in the local time zone (the user's or the site's) to UTC. Unlike
    /// <see cref="ILocalClock.ConvertToUtcAsync(DateTime)"/>, a time a daylight-saving change skips moves forward by the
    /// gap, and one that happens twice is the earlier of the two, so a form never fails on it.
    /// </summary>
    /// <param name="localClock">The local clock.</param>
    /// <param name="local">The wall-clock time; its kind is ignored.</param>
    /// <returns>The UTC time.</returns>
    public static async Task<DateTime> ToUtcLenientAsync(this ILocalClock localClock, DateTime local)
    {
        ArgumentNullException.ThrowIfNull(localClock);

        var timeZone = await localClock.GetLocalTimeZoneAsync();

        return CalendarTime.ToUtc(local, timeZone?.TimeZoneId);
    }

    /// <summary>
    /// Reads a date and time written as text, such as <c>2026-12-20T09:00</c>: a time in the local time zone (the user's
    /// or the site's), or the instant it names when it ends with an offset or a <c>Z</c>.
    /// </summary>
    /// <param name="localClock">The local clock.</param>
    /// <param name="text">The text.</param>
    /// <returns>The time in the local time zone and in UTC, or <see langword="null"/> when the text is not a date.</returns>
    public static async Task<(DateTime Local, DateTime Utc)?> ReadTimeAsync(this ILocalClock localClock, string text)
    {
        ArgumentNullException.ThrowIfNull(localClock);

        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        // DateTime.TryParse would turn a time with an offset into the server's own time zone.
        if (OffsetPattern().IsMatch(text) && DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var instant))
        {
            return ((await localClock.ConvertToLocalAsync(instant)).DateTime, instant.UtcDateTime);
        }

        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out var parsed))
        {
            return null;
        }

        var local = DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified);

        return (local, await localClock.ToUtcLenientAsync(local));
    }

    [GeneratedRegex(@"\d:\d{2}.*(Z|GMT|[+-]\d{2}(:?\d{2})?)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex OffsetPattern();
}
