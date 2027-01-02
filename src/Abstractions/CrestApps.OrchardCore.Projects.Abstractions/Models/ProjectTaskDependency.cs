namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A link from a task to one it depends on.
/// </summary>
public sealed class ProjectTaskDependency
{
    /// <summary>
    /// Gets or sets the task this one depends on.
    /// </summary>
    public string PredecessorTaskId { get; set; }

    /// <summary>
    /// Gets or sets how the two tasks are linked.
    /// </summary>
    public ProjectDependencyType Type { get; set; }

    /// <summary>
    /// Gets or sets the lag, in working minutes; negative is a lead.
    /// </summary>
    public int LagMinutes { get; set; }
}
