using NodaTime;
using OrchardCore.Modules;
using OrchardCore.Settings;
using IClock = OrchardCore.Modules.IClock;

namespace CrestApps.OrchardCore.Core.Services;

/// <summary>
/// Tells the site's time zone and the day in it, whoever asks. Use it for rules that must give the same answer to every user and
/// in the background, such as the day a charge counts on; <see cref="ILocalClock"/> answers in the time zone of the user
/// signed in.
/// </summary>
public sealed class SiteCalendar
{
    private readonly ISiteService _siteService;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="SiteCalendar"/> class.
    /// </summary>
    /// <param name="siteService">Holds the site's time zone.</param>
    /// <param name="clock">The clock.</param>
    public SiteCalendar(
        ISiteService siteService,
        IClock clock)
    {
        _siteService = siteService;
        _clock = clock;
    }

    /// <summary>
    /// Gets the site's time zone, as Orchard Core reads it: the one in the settings, else the server's.
    /// </summary>
    /// <returns>The id of the time zone; UTC when there is none.</returns>
    public async Task<string> GetTimeZoneIdAsync()
    {
        var timeZoneId = (await _siteService.GetSiteSettingsAsync())?.TimeZoneId;

        return string.IsNullOrEmpty(timeZoneId)
            ? _clock.GetSystemTimeZone()?.TimeZoneId ?? "UTC"
            : _clock.GetTimeZone(timeZoneId)?.TimeZoneId ?? timeZoneId;
    }

    /// <summary>
    /// Gets today's date in the site's time zone, or in the server's when the site has none.
    /// </summary>
    /// <returns>The date.</returns>
    public async Task<DateOnly> GetTodayAsync()
    {
        var timeZoneId = (await _siteService.GetSiteSettingsAsync())?.TimeZoneId;
        var timeZone = string.IsNullOrEmpty(timeZoneId) ? _clock.GetSystemTimeZone() : _clock.GetTimeZone(timeZoneId);
        var now = new DateTimeOffset(DateTime.SpecifyKind(_clock.UtcNow, DateTimeKind.Utc));

        return DateOnly.FromDateTime(_clock.ConvertToTimeZone(now, timeZone).DateTime);
    }

    /// <summary>
    /// Gets the moment a day starts in the site's time zone. Where the clock changes at midnight, it is the first moment of the day.
    /// </summary>
    /// <param name="day">The day.</param>
    /// <returns>The moment, in UTC.</returns>
    public async Task<DateTime> GetStartOfDayUtcAsync(DateOnly day)
    {
        var timeZone = DateTimeZoneProviders.Tzdb.GetZoneOrNull(await GetTimeZoneIdAsync()) ?? DateTimeZone.Utc;

        return timeZone.AtStartOfDay(LocalDate.FromDateOnly(day)).ToDateTimeUtc();
    }
}
