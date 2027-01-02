namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// What the schedule of a project became after a recalculation.
/// </summary>
public sealed class ProjectScheduleOutcome
{
    /// <summary>
    /// Gets or sets why the schedule could not be worked out, or <see langword="null"/>.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets or sets the task the error is about.
    /// </summary>
    public string ErrorTaskId { get; set; }

    /// <summary>
    /// Gets or sets how many tasks changed and were saved.
    /// </summary>
    public int ChangedTasks { get; set; }

    /// <summary>
    /// Gets or sets the tasks pinned earlier than their predecessors allow.
    /// </summary>
    public IReadOnlyList<string> PinConflicts { get; set; } = [];

    /// <summary>
    /// Gets whether the schedule was worked out.
    /// </summary>
    public bool Succeeded => Error is null;
}
