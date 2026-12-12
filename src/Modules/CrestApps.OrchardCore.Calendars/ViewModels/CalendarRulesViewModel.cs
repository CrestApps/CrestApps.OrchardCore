using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Calendars.ViewModels;

/// <summary>
/// The Overlaps card of the calendar editor.
/// </summary>
public class CalendarRulesViewModel
{
    /// <summary>
    /// Gets or sets whether the calendar limits overlapping events.
    /// </summary>
    public bool LimitOverlaps { get; set; }

    /// <summary>
    /// Gets or sets how many busy events may overlap.
    /// </summary>
    public int Capacity { get; set; } = 1;

    /// <summary>
    /// Gets or sets the room or piece of equipment the calendar is a part of, or <see langword="null"/>.
    /// </summary>
    public string ParentCalendarId { get; set; }

    /// <summary>
    /// Gets or sets whether the calendar is a room or a piece of equipment, which can be a part of another one.
    /// </summary>
    [BindNever]
    public bool IsResource { get; set; }

    /// <summary>
    /// Gets or sets the rooms and equipment the calendar can be a part of.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> ParentOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the names of the calendars that are parts of this one, at every level.
    /// </summary>
    [BindNever]
    public IList<string> Parts { get; set; } = [];
}
