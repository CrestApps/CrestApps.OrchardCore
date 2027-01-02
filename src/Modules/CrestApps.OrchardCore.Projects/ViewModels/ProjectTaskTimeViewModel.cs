using CrestApps.OrchardCore.Projects.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// The form that logs time on a project task.
/// </summary>
public class ProjectTaskTimeViewModel
{
    /// <summary>Gets or sets the day, in the viewer's time zone.</summary>
    public DateOnly Date { get; set; }

    /// <summary>Gets or sets the start, in the viewer's time zone.</summary>
    public TimeOnly StartTime { get; set; }

    /// <summary>Gets or sets the hours.</summary>
    public decimal Hours { get; set; }

    /// <summary>Gets or sets the Time Tracker stage.</summary>
    public string StageId { get; set; }

    /// <summary>Gets or sets what was done.</summary>
    public string Note { get; set; }

    /// <summary>Gets or sets the task.</summary>
    [BindNever]
    public ProjectTask Task { get; set; }

    /// <summary>Gets or sets the project.</summary>
    [BindNever]
    public Project Project { get; set; }

    /// <summary>Gets or sets the stages to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Stages { get; set; } = [];
}
