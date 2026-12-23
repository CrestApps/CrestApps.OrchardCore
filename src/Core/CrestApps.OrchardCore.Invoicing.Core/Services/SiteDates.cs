using CrestApps.OrchardCore.Calendars;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The days of the site, for what is dated, due or charged: in the site's time zone whoever is signed in, where
/// <see cref="ILocalClock"/> gives the day of the user who happens to ask.
/// </summary>
public static class SiteDates
{
    /// <summary>
    /// Gets the site's time zone, as Orchard Core reads it: the one in the settings, else the server's.
    /// </summary>
    /// <param name="siteService">The site.</param>
    /// <param name="clock">The clock.</param>
    /// <returns>The id of the time zone; UTC when there is none.</returns>
    public static async Task<string> GetTimeZoneIdAsync(ISiteService siteService, IClock clock)
    {
        ArgumentNullException.ThrowIfNull(siteService);
        ArgumentNullException.ThrowIfNull(clock);

        return CalendarTime.NormalizeZoneId((await siteService.GetSiteSettingsAsync())?.TimeZoneId)
            ?? CalendarTime.NormalizeZoneId(clock.GetSystemTimeZone()?.TimeZoneId)
            ?? "UTC";
    }

    /// <summary>
    /// Gets the day it is at the site.
    /// </summary>
    /// <param name="siteService">The site.</param>
    /// <param name="clock">The clock.</param>
    /// <returns>The day.</returns>
    public static async Task<DateOnly> GetTodayAsync(ISiteService siteService, IClock clock)
        => DateOnly.FromDateTime(CalendarTime.ToLocal(clock.UtcNow, await GetTimeZoneIdAsync(siteService, clock)));

    /// <summary>
    /// Converts a time of day at the site to UTC.
    /// </summary>
    /// <param name="siteService">The site.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="day">The day.</param>
    /// <param name="time">The time of day; midnight when it isn't given.</param>
    /// <returns>The time, in UTC.</returns>
    public static async Task<DateTime> ToUtcAsync(ISiteService siteService, IClock clock, DateOnly day, TimeOnly time = default)
        => CalendarTime.ToUtc(day.ToDateTime(time), await GetTimeZoneIdAsync(siteService, clock));
}
