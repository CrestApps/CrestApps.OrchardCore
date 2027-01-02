namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// A phase of a project: a summary of the tasks under it, directly or through nested phases. Its dates and effort roll
/// up from those tasks after each recalculation.
/// </summary>
public sealed class ProjectPhase
{
    /// <summary>
    /// Gets or sets the id, unique within the project.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the order among the phases of the same parent.
    /// </summary>
    public int Order { get; set; }

    /// <summary>
    /// Gets or sets the phase this one sits in, or <see langword="null"/> at the top.
    /// </summary>
    public string ParentPhaseId { get; set; }

    /// <summary>
    /// Gets or sets whether the phase is completed. A phase completes only when all its tasks are completed or
    /// cancelled (plan M11 D rule 4).
    /// </summary>
    public bool Completed { get; set; }

    /// <summary>
    /// Gets or sets the earliest start of its tasks, in UTC, or <see langword="null"/> when it has none.
    /// </summary>
    public DateTime? StartUtc { get; set; }

    /// <summary>
    /// Gets or sets the latest finish of its tasks, in UTC, or <see langword="null"/> when it has none.
    /// </summary>
    public DateTime? FinishUtc { get; set; }

    /// <summary>
    /// Gets or sets the working minutes of its tasks.
    /// </summary>
    public int EffortMinutes { get; set; }
}
