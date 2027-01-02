namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A phase as rolled up from its tasks.
/// </summary>
public sealed class ScheduledPhase
{
    /// <summary>
    /// Gets or sets the phase's id.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the earliest start of its tasks, or <see langword="null"/> when it has none.
    /// </summary>
    public DateTime? StartLocal { get; set; }

    /// <summary>
    /// Gets or sets the latest finish of its tasks, or <see langword="null"/> when it has none.
    /// </summary>
    public DateTime? FinishLocal { get; set; }

    /// <summary>
    /// Gets or sets the working minutes of its tasks.
    /// </summary>
    public int EffortMinutes { get; set; }
}
