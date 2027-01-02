using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.ViewModels;

/// <summary>
/// The actions of a task's row in the task list.
/// </summary>
public class ProjectTaskActionsViewModel
{
    /// <summary>Gets or sets the task.</summary>
    public ProjectTask Task { get; set; }

    /// <summary>Gets or sets whether the viewer may log time on it.</summary>
    public bool CanLogTime { get; set; }
}
