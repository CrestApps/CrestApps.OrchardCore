using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Core.Services;

/// <summary>
/// Tells the day in the site's time zone, whoever asks. Use it for rules that must give the same answer to every user and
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
}
