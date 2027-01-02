using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// A dependency row of the template editor: a task, one task it depends on, how, and the lag. A task has as many rows
/// as it has predecessors.
/// </summary>
public class ProjectTemplateDependencyRow
{
    /// <summary>Gets or sets the task that waits, by its id in the template.</summary>
    public string TaskId { get; set; }

    /// <summary>Gets or sets the task it depends on, by its id in the template.</summary>
    public string PredecessorId { get; set; }

    /// <summary>Gets or sets how it depends on it.</summary>
    public ProjectDependencyType Type { get; set; }

    /// <summary>Gets or sets the lag, in working hours.</summary>
    public decimal LagHours { get; set; }
}
