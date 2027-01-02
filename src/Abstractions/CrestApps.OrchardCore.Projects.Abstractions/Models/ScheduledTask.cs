namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A task as scheduled.
/// </summary>
public sealed class ScheduledTask
{
    /// <summary>
    /// Gets or sets the task's id.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the early start, as the start of its first working minute, local wall time.
    /// </summary>
    public DateTime StartLocal { get; set; }

    /// <summary>
    /// Gets or sets the early finish, as the end of its last working minute, local wall time.
    /// </summary>
    public DateTime FinishLocal { get; set; }

    /// <summary>
    /// Gets or sets the early start, in working minutes from the project start.
    /// </summary>
    public int EarlyStart { get; set; }

    /// <summary>
    /// Gets or sets the early finish, in working minutes from the project start.
    /// </summary>
    public int EarlyFinish { get; set; }

    /// <summary>
    /// Gets or sets the late start, in working minutes from the project start.
    /// </summary>
    public int LateStart { get; set; }

    /// <summary>
    /// Gets or sets the total slack, in working minutes; negative only when a pin conflicts.
    /// </summary>
    public int TotalSlackMinutes { get; set; }

    /// <summary>
    /// Gets or sets whether the task is critical: it has no slack.
    /// </summary>
    public bool Critical { get; set; }

    /// <summary>
    /// Gets or sets whether the task is pinned earlier than its predecessors allow.
    /// </summary>
    public bool PinConflict { get; set; }
}
