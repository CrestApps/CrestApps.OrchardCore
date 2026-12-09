using System.Globalization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Learning.Core.Services;

/// <summary>
/// Writes stored UTC times in the user's or the site's time zone for the Learning AI tools and their services, so a
/// person never sees a UTC time.
/// </summary>
public static class LearningLocalTime
{
    /// <summary>
    /// Writes a UTC time in the local time zone as "yyyy-MM-dd HH:mm".
    /// </summary>
    /// <param name="localClock">The local clock.</param>
    /// <param name="utc">The UTC time.</param>
    /// <returns>The local time, or <see langword="null"/> without a time.</returns>
    public static async Task<string> FormatAsync(ILocalClock localClock, DateTime? utc)
    {
        ArgumentNullException.ThrowIfNull(localClock);

        if (utc is not { } value)
        {
            return null;
        }

        var local = await localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc)));

        return local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Gets the id of the local time zone.
    /// </summary>
    /// <param name="localClock">The local clock.</param>
    /// <returns>The time zone id.</returns>
    public static async Task<string> TimeZoneAsync(ILocalClock localClock)
    {
        ArgumentNullException.ThrowIfNull(localClock);

        return (await localClock.GetLocalTimeZoneAsync())?.TimeZoneId;
    }
}
