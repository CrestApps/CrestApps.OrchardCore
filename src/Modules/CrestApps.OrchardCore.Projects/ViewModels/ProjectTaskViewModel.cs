using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// The editor of a project task.
/// </summary>
public class ProjectTaskViewModel
{
    /// <summary>Gets or sets the number, shown once given.</summary>
    [BindNever]
    public string Number { get; set; }

    /// <summary>Gets or sets the title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the description.</summary>
    public string Description { get; set; }

    /// <summary>Gets or sets the phase.</summary>
    public string PhaseId { get; set; }

    /// <summary>Gets or sets whether it is a milestone.</summary>
    public bool IsMilestone { get; set; }

    /// <summary>Gets or sets the duration, in hours of working time.</summary>
    public decimal DurationHours { get; set; }

    /// <summary>Gets or sets the estimated effort, in hours.</summary>
    public decimal EstimateHours { get; set; }

    /// <summary>Gets or sets the effort still to do, in hours.</summary>
    public decimal RemainingHours { get; set; }

    /// <summary>Gets or sets the assignee.</summary>
    public string AssigneeUserId { get; set; }

    /// <summary>Gets or sets the work role.</summary>
    public string WorkRoleId { get; set; }

    /// <summary>Gets or sets the pinned start, local to the viewer.</summary>
    public DateTime? PinnedStart { get; set; }

    /// <summary>Gets or sets whether an achieved milestone bills its agreement milestone.</summary>
    public bool BillingTrigger { get; set; }

    /// <summary>Gets or sets the dependencies, then empty rows to add more.</summary>
    public List<ProjectDependencyRow> Dependencies { get; set; } = [];

    /// <summary>Gets or sets the phases to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> Phases { get; set; } = [];

    /// <summary>Gets or sets the work roles to choose from.</summary>
    [BindNever]
    public IList<SelectListItem> WorkRoles { get; set; } = [];

    /// <summary>Gets or sets the other tasks of the project, to depend on.</summary>
    [BindNever]
    public IList<SelectListItem> Tasks { get; set; } = [];
}
