using CrestApps.OrchardCore.Calendars.Models;

namespace CrestApps.OrchardCore.Calendars.ViewModels;

/// <summary>
/// The calendar view page.
/// </summary>
public class CalendarViewViewModel
{
    /// <summary>
    /// Gets or sets the calendars the viewer can see.
    /// </summary>
    public IList<CalendarViewCalendar> Calendars { get; set; } = [];

    /// <summary>
    /// Gets or sets the page's title when it shows one calendar of a type that belongs to another page (such as the
    /// change calendar); <see langword="null"/> for the Calendar page.
    /// </summary>
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the name of the page the shown calendar belongs to, for the breadcrumb.
    /// </summary>
    public string ParentName { get; set; }

    /// <summary>
    /// Gets or sets the URL of the page the shown calendar belongs to.
    /// </summary>
    public string ParentUrl { get; set; }

    /// <summary>
    /// Gets or sets the settings the page's script reads, as JSON.
    /// </summary>
    public string ConfigurationJson { get; set; }

    /// <summary>
    /// Gets or sets whether the viewer may create calendars.
    /// </summary>
    public bool CanCreateCalendars { get; set; }

    /// <summary>
    /// Gets or sets whether the viewer may see other people's schedules.
    /// </summary>
    public bool CanViewSchedules { get; set; }

    /// <summary>
    /// Gets or sets the categories the viewer can filter by: their own and the shared ones.
    /// </summary>
    public IList<CalendarCategory> Categories { get; set; } = [];

    /// <summary>
    /// Gets or sets whose schedule is shown: empty for the viewer's calendars, <c>everyone</c>, or <c>people</c>.
    /// </summary>
    public string ScheduleMode { get; set; }

    /// <summary>
    /// Gets or sets the names of the people whose schedules are shown.
    /// </summary>
    public IList<string> ScheduleNames { get; set; } = [];

    /// <summary>
    /// Gets or sets the people whose schedules are shown, as the user picker's initial items JSON.
    /// </summary>
    public string SchedulePeopleJson { get; set; } = "[]";
}
