using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Calendars;
using CrestApps.OrchardCore.Projects.Models;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Projects.Core.Scheduling;

/// <summary>
/// Gives a project its working calendar: the weekly hours, holidays and special days of its Business Hours schedule,
/// or Monday to Friday, 09:00 to 17:00 in the site's time zone when it has none (or no source knows it).
/// </summary>
public sealed class ProjectCalendarResolver
{
    private readonly IEnumerable<IHoursScheduleSource> _sources;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectCalendarResolver"/> class.
    /// </summary>
    /// <param name="sources">The sources of hours schedules.</param>
    /// <param name="siteService">The site service.</param>
    public ProjectCalendarResolver(IEnumerable<IHoursScheduleSource> sources, ISiteService siteService)
    {
        _sources = sources;
        _siteService = siteService;
    }

    /// <summary>
    /// Gets the calendar of a project.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The calendar.</returns>
    public async Task<WorkingCalendar> GetAsync(Project project, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);

        if (!string.IsNullOrEmpty(project.HoursScheduleId))
        {
            foreach (var source in _sources)
            {
                if (await source.FindAsync(project.HoursScheduleId, cancellationToken) is { } schedule && FromHours(schedule) is { } calendar)
                {
                    return calendar;
                }
            }
        }

        var site = await _siteService.GetSiteSettingsAsync();

        return WorkingCalendar.Standard(string.IsNullOrEmpty(site?.TimeZoneId) ? "UTC" : site.TimeZoneId);
    }

    /// <summary>
    /// Reads a Business Hours schedule as a working calendar. Windows that run past midnight count to midnight.
    /// </summary>
    /// <param name="schedule">The schedule.</param>
    /// <returns>The calendar, or <see langword="null"/> when the schedule is never open.</returns>
    public static WorkingCalendar FromHours(HoursSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        var calendar = new WorkingCalendar { TimeZoneId = string.IsNullOrEmpty(schedule.TimeZoneId) ? "UTC" : schedule.TimeZoneId };

        foreach (var window in schedule.Windows ?? [])
        {
            if (window.OpenMinute is < 0 or > 1440 || window.CloseMinute is < 0 or > 1440)
            {
                continue;
            }

            if (!calendar.Weekly.TryGetValue(window.Day, out var windows))
            {
                calendar.Weekly[window.Day] = windows = [];
            }

            windows.Add(new WorkingWindow(window.OpenMinute, window.CloseMinute));
        }

        foreach (var exception in schedule.DateExceptions ?? [])
        {
            if (exception.Closed)
            {
                calendar.Holidays.Add(exception.Date);
            }
            else
            {
                calendar.Special[exception.Date] = [new WorkingWindow(exception.OpenMinute, exception.CloseMinute)];
            }
        }

        return calendar.Weekly.Count == 0 && calendar.Special.Count == 0 ? null : calendar;
    }

    /// <summary>
    /// Turns a local wall time of a calendar into UTC. A time the clocks skip is read after the gap.
    /// </summary>
    /// <param name="calendar">The calendar.</param>
    /// <param name="local">The local time.</param>
    /// <returns>The time in UTC.</returns>
    public static DateTime ToUtc(WorkingCalendar calendar, DateTime local)
        => CalendarTime.ToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), ZoneOf(calendar));

    /// <summary>
    /// Turns a time in UTC into the local wall time of a calendar.
    /// </summary>
    /// <param name="calendar">The calendar.</param>
    /// <param name="utc">The time in UTC.</param>
    /// <returns>The local time.</returns>
    public static DateTime ToLocal(WorkingCalendar calendar, DateTime utc)
        => DateTime.SpecifyKind(CalendarTime.ToLocal(DateTime.SpecifyKind(utc, DateTimeKind.Utc), ZoneOf(calendar)), DateTimeKind.Unspecified);

    private static string ZoneOf(WorkingCalendar calendar)
        => CalendarTime.IsValidZone(calendar?.TimeZoneId) ? calendar.TimeZoneId : "UTC";
}
