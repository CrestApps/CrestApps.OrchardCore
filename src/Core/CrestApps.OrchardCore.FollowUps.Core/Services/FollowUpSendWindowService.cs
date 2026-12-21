using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.FollowUps.Models;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Finds when a follow-up step may be sent: the site's time zone, the time of day of the kind's send window, and the
/// open hours of its business hours schedule when the Business Hours feature is on.
/// </summary>
public sealed class FollowUpSendWindowService
{
    private const int MaxRounds = 30;

    private static readonly TimeSpan _lookAhead = TimeSpan.FromDays(14);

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
    /// <param name="timeZoneId">The time zone, an IANA id.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The time, in UTC. A business hours schedule no source knows counts as open.</returns>
    public async Task<DateTime> NextOpenUtcAsync(DateTime utc, FollowUpSendWindow window, string timeZoneId, CancellationToken cancellationToken = default)
    {
        var candidate = FollowUpSchedules.NextOpenUtc(utc, window, timeZoneId);

        if (string.IsNullOrEmpty(window?.HoursScheduleId) || _openHoursService is null)
        {
            return candidate;
        }

        for (var round = 0; round < MaxRounds; round++)
        {
            var openWindows = await _openHoursService.GetOpenWindowsAsync(window.HoursScheduleId, candidate, candidate + _lookAhead, timeZoneId, cancellationToken);

            if (openWindows is null)
            {
                return candidate;
            }

            var open = openWindows.FirstOrDefault(openWindow => openWindow.EndUtc > candidate);

            if (open.IsEmpty)
            {
                candidate += _lookAhead;

                continue;
            }

            var start = open.StartUtc > candidate ? open.StartUtc : candidate;
            var next = FollowUpSchedules.NextOpenUtc(start, window, timeZoneId);

            if (next == start)
            {
                return start;
            }

            candidate = next;
        }

        return candidate;
    }
}
