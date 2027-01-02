using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// The schedule and team card of the project editor.
/// </summary>
public class ProjectScheduleTeamViewModel
{
    /// <summary>Gets or sets the start day.</summary>
    public DateOnly StartDate { get; set; }

    /// <summary>Gets or sets the target end day.</summary>
    public DateOnly? TargetEndDate { get; set; }

    /// <summary>Gets or sets the Business Hours schedule.</summary>
    public string HoursScheduleId { get; set; }

    /// <summary>Gets or sets the manager.</summary>
    public string ManagerUserId { get; set; }

    /// <summary>Gets or sets the team.</summary>
    public string[] TeamUserIds { get; set; } = [];

    /// <summary>Gets or sets the schedules to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Schedules { get; set; } = [];
}
