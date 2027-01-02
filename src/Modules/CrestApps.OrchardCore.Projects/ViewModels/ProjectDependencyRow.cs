using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// A dependency row of the task editor.
/// </summary>
public class ProjectDependencyRow
{
    /// <summary>Gets or sets the task depended on; a row without one is left out.</summary>
    public string PredecessorTaskId { get; set; }

    /// <summary>Gets or sets the type.</summary>
    public ProjectDependencyType Type { get; set; }

    /// <summary>Gets or sets the lag, in hours of working time; negative is a lead.</summary>
    public decimal LagHours { get; set; }
}
