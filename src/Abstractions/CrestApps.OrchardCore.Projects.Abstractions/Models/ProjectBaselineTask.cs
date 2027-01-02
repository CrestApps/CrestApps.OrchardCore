namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A task as a baseline captured it.
/// </summary>
public sealed class ProjectBaselineTask
{
    /// <summary>
    /// Gets or sets the task.
    /// </summary>
    public string TaskId { get; set; }

    /// <summary>
    /// Gets or sets its start, in UTC.
    /// </summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>
    /// Gets or sets its finish, in UTC.
    /// </summary>
    public DateTime? FinishUtc { get; set; }

    /// <summary>
    /// Gets or sets its estimated effort, in minutes.
    /// </summary>
    public int EstimateMinutes { get; set; }
}
