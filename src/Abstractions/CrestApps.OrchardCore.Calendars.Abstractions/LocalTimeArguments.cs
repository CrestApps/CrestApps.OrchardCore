using System.Globalization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Calendars;

/// <summary>
/// Reads the date-times that AI tools and other text input take as wall-clock times in the user's or the site's time zone (never UTC), as the admin
/// forms take them, and converts them to UTC with <see cref="LocalClockExtensions.ToUtcLenientAsync"/>, so a time a
/// daylight-saving change skips or repeats is accepted.
/// </summary>
public static class LocalTimeArguments
{
    // The formats a local date-time argument is accepted in; a date alone means midnight.
    private static readonly string[] _formats = ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd"];

    private static readonly string[] _allFormats = [.. _formats, "yyyy-MM-ddTHH:mm:ss.FFFFFFF", "yyyy-MM-dd HH:mm:ss"];

    // The end of a text that says how far its time is from UTC.
    private static readonly char[] _offsetSigns = ['+', '-'];

    /// <summary>
    /// Reads the date and time a model gives for what a person said, such as "January 15 at 6pm": the time on the clock where the
    /// site is. Models often end it with a Z, which they mean nothing by, so that is read as the local time too. A text with
    /// another offset, such as -08:00, says exactly when it is.
    /// </summary>
    /// <param name="localClock">The local clock, whose time zone the text is in.</param>
    /// <param name="text">The text, such as <c>2027-01-15T18:00</c>.</param>
    /// <returns>The UTC time, or <see langword="null"/> when the text is no date and time.</returns>
    public static async Task<DateTime?> ReadAsync(ILocalClock localClock, string text)
    {
        ArgumentNullException.ThrowIfNull(localClock);

        text = text?.Trim() ?? string.Empty;

        var time = text.TrimEnd('Z', 'z');
        var offsetIndex = time.LastIndexOfAny(_offsetSigns);

        if (offsetIndex > time.IndexOf(':') && time.Contains(':'))
        {
            if (!TimeSpan.TryParseExact(time.AsSpan(offsetIndex + 1), [@"hh\:mm", "hhmm", "hh"], CultureInfo.InvariantCulture, out var offset))
            {
                return null;
            }

            if (offset != TimeSpan.Zero)
            {
                return TryParseLocal(time[..offsetIndex], out var there)
                    ? DateTime.SpecifyKind(time[offsetIndex] == '+' ? there - offset : there + offset, DateTimeKind.Utc)
                    : null;
            }

            time = time[..offsetIndex];
        }

        return TryParseLocal(time, out var local)
            ? DateTime.SpecifyKind(await localClock.ToUtcLenientAsync(local), DateTimeKind.Utc)
            : null;
    }

    // The first and the last year are left out: a time zone moves them out of what a date can be.
    private static bool TryParseLocal(string text, out DateTime local)
        => DateTime.TryParseExact(text.Trim(), _allFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out local) && local.Year is > 1 and < 9999;

    /// <summary>
    /// Reads a time that already happened, such as when a payment was received, entered in the local time zone.
    /// </summary>
    /// <param name="localClock">The local clock, whose time zone the text is in.</param>
    /// <param name="clock">The clock that says what time it is now.</param>
    /// <param name="text">The text; blank means the argument was not given.</param>
    /// <param name="refused">How a refusal starts, such as "Nothing was recorded".</param>
    /// <param name="argumentName">The argument's name, such as <c>receivedAt</c>.</param>
    /// <param name="what">What the time is, for the refusal of a time in the future, such as "the time the payment was received".</param>
    /// <returns>The UTC time, <see langword="null"/> when nothing was given, or the sentence that says why it is refused.</returns>
    public static async Task<(DateTime? Utc, string Error)> ReadPastAsync(ILocalClock localClock, IClock clock, string text, string refused, string argumentName, string what)
    {
        ArgumentNullException.ThrowIfNull(localClock);
        ArgumentNullException.ThrowIfNull(clock);

        if (string.IsNullOrWhiteSpace(text))
        {
            return (null, null);
        }

        if (!DateTime.TryParseExact(text.Trim(), _formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local))
        {
            return (null, $"{refused}: give {argumentName} as yyyy-MM-ddTHH:mm in the site's time zone.");
        }

        var utc = DateTime.SpecifyKind(await localClock.ToUtcLenientAsync(DateTime.SpecifyKind(local, DateTimeKind.Unspecified)), DateTimeKind.Utc);

        return utc > clock.UtcNow
            ? (null, $"{refused}: {what} can't be in the future.")
            : (utc, null);
    }
}
