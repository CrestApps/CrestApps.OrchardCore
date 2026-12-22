using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;
using CrestApps.OrchardCore.FollowUps.Models;

namespace CrestApps.OrchardCore.FollowUps.ViewModels;

/// <summary>
/// Content &gt; Follow-ups: the filters and the page of follow-ups.
/// </summary>
public class FollowUpsIndexViewModel
{
    /// <summary>
    /// The due filter of follow-ups whose next step is late.
    /// </summary>
    public const string OverdueFilter = "Overdue";

    /// <summary>
    /// The due filter of follow-ups whose next step is due by the end of today.
    /// </summary>
    public const string TodayFilter = "Today";

    /// <summary>
    /// The due filter of follow-ups whose next step is due within seven days.
    /// </summary>
    public const string WeekFilter = "Week";

    /// <summary>
    /// Gets or sets the kind's name; empty for every kind.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the state: <c>Open</c>, a state's name, or <c>All</c>.
    /// </summary>
    public string State { get; set; }

    /// <summary>
    /// Gets or sets the due filter; empty for any time.
    /// </summary>
    public string Due { get; set; }

    /// <summary>
    /// Gets or sets the kinds to choose from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> KindOptions { get; set; } = [];

    /// <summary>
    /// Gets or sets the kinds' display names, by name.
    /// </summary>
    [BindNever]
    public IDictionary<string, string> KindNames { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the page of follow-ups.
    /// </summary>
    [BindNever]
    public AdminListContext<FollowUp> List { get; set; }
}
