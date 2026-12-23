using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Finds when a follow-up step may be sent: the time of day of the kind's send window in the site's time zone, and the open
/// hours of its business hours schedule, in the schedule's own time zone, when the Business Hours feature is on.
/// </summary>
public sealed class FollowUpSendWindowService
{
    // How far ahead an opening is looked for, and how much of it is read at a time.
    private static readonly TimeSpan _horizon = TimeSpan.FromDays(366);
    private static readonly TimeSpan _period = TimeSpan.FromDays(28);

    private readonly ISiteService _siteService;
    private readonly IClock _clock;
    private readonly IOpenHoursService _openHoursService;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpSendWindowService"/> class.
    /// </summary>
    /// <param name="siteService">The site service, for the site's time zone.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="openHoursServices">The open hours service, when the Business Hours feature is on; none otherwise.</param>
    public FollowUpSendWindowService(ISiteService siteService, IClock clock, IEnumerable<IOpenHoursService> openHoursServices)
    {
        _siteService = siteService;
        _clock = clock;
        _openHoursService = openHoursServices?.FirstOrDefault();
    }

    /// <summary>
    /// Gets the site's time zone, which schedules and send windows are read in.
    /// </summary>
    /// <returns>The IANA time zone id.</returns>
    public async Task<string> GetTimeZoneIdAsync()
    {
        var zone = (await _siteService.GetSiteSettingsAsync()).TimeZoneId;

        return string.IsNullOrEmpty(zone) ? _clock.GetSystemTimeZone().TimeZoneId : zone;
    }

    /// <summary>
    /// Gets the first time at or after <paramref name="utc"/> the send window is open.
    /// </summary>
    /// <param name="utc">The earliest time, in UTC.</param>
    /// <param name="window">The send window; <see langword="null"/> is always open.</param>
    /// <param name="timeZoneId">The time zone of the window's time of day, an IANA id.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>
    /// The time, in UTC, or <see langword="null"/> when the time of day and the business hours are never open together in
    /// the next year. A business hours schedule no source knows counts as open.
    /// </returns>
    public async Task<DateTime?> NextOpenUtcAsync(DateTime utc, FollowUpSendWindow window, string timeZoneId, CancellationToken cancellationToken = default)
    {
        var candidate = FollowUpSchedules.NextOpenUtc(utc, window, timeZoneId);

        if (string.IsNullOrEmpty(window?.HoursScheduleId) || _openHoursService is null)
        {
            return candidate;
        }

        var endUtc = utc + _horizon;

        for (var fromUtc = candidate; fromUtc < endUtc; fromUtc += _period)
        {
            // A schedule knows its own time zone, and its holidays are dates there.
            var openWindows = await _openHoursService.GetOpenWindowsAsync(window.HoursScheduleId, fromUtc, fromUtc + _period, timeZoneId: null, cancellationToken);

            if (openWindows is null)
            {
                return candidate;
            }

            foreach (var openWindow in openWindows.Where(openWindow => openWindow.EndUtc > candidate).OrderBy(openWindow => openWindow.StartUtc))
            {
                var opensUtc = FollowUpSchedules.NextOpenUtc(openWindow.StartUtc > candidate ? openWindow.StartUtc : candidate, window, timeZoneId);

                if (opensUtc < openWindow.EndUtc)
                {
                    return opensUtc;
                }
            }
        }

        return null;
    }
}
