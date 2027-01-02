namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A task of a network.
/// </summary>
public sealed class ScheduleTask
{
    /// <summary>
    /// Gets or sets the id, unique in the network.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the duration, in working minutes; 0 is a milestone.
    /// </summary>
    public int Minutes { get; set; }

    /// <summary>
    /// Gets or sets the phase the task sits directly in, or <see langword="null"/>.
    /// </summary>
    public string PhaseId { get; set; }

    /// <summary>
    /// Gets or sets the pinned start, in local wall time of the calendar's zone, or <see langword="null"/>.
    /// </summary>
    public DateTime? PinnedStartLocal { get; set; }

    /// <summary>
    /// Gets or sets the tasks it depends on.
    /// </summary>
    public IReadOnlyList<ScheduleLink> DependsOn { get; set; } = [];
}
