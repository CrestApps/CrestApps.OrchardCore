using CrestApps.OrchardCore.BusinessHours;
using CrestApps.OrchardCore.BusinessHours.Models;
using CrestApps.OrchardCore.BusinessHours.Services;
using CrestApps.OrchardCore.Projects.Models;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Projects.Core.Scheduling;

/// <summary>
/// Gives a project its working hours: its Business Hours schedule, or Monday to Friday, 09:00 to 17:00 in the site's
/// time zone when it has none, no source knows it, or its week has no open time to plan in.
/// </summary>
public sealed class ProjectCalendarResolver
{
    // A Sunday, to read the seven days of a week from.
    private static readonly DateOnly _sunday = new(2026, 1, 4);

    private readonly IOpenHoursService _openHours;
    private readonly ISiteService _siteService;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectCalendarResolver"/> class.
    /// </summary>
    /// <param name="openHours">The Business Hours schedules.</param>
    /// <param name="siteService">The site service.</param>
    public ProjectCalendarResolver(IOpenHoursService openHours, ISiteService siteService)
    {
        _openHours = openHours;
        _siteService = siteService;
    }

    /// <summary>
    /// Gets the working hours of a project.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The schedule.</returns>
    public async Task<HoursSchedule> GetAsync(Project project, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);

        if (await _openHours.FindScheduleAsync(project.HoursScheduleId, cancellationToken) is { } schedule && HasOpenWeek(schedule))
        {
            return schedule;
        }

        var site = await _siteService.GetSiteSettingsAsync();

        return HoursSchedule.OfficeWeek(site?.TimeZoneId);
    }

    // The week without its date exceptions: a few special days alone would run out before a long project ends.
    private static bool HasOpenWeek(HoursSchedule schedule)
    {
        var week = new HoursSchedule { Windows = schedule.Windows };

        return Enumerable.Range(0, 7)
            .SelectMany(day => HoursScheduleEvaluator.GetDayStretches(week, _sunday.AddDays(day)))
            .Any(stretch => stretch.Close > stretch.Open);
    }
}
