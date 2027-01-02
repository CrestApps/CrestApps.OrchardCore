namespace CrestApps.OrchardCore.Projects.Models;

/// <summary>
/// The schedule of a network: each task's early dates, slack and critical flag, and each phase's rollup; or why the
/// network was refused, with no dates at all.
/// </summary>
public sealed class ScheduleResult
{
    /// <summary>
    /// Gets or sets why the network was refused, one of <see cref="ProjectsConstants.ScheduleErrors"/>, or
    /// <see langword="null"/>.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets or sets the task the error is about, when one is.
    /// </summary>
    public string ErrorTaskId { get; set; }

    /// <summary>
    /// Gets whether the network was scheduled.
    /// </summary>
    public bool Succeeded => Error is null;

    /// <summary>
    /// Gets or sets the first working minute of the project, local wall time.
    /// </summary>
    public DateTime ProjectStartLocal { get; set; }

    /// <summary>
    /// Gets or sets the latest finish of all tasks, local wall time.
    /// </summary>
    public DateTime ProjectFinishLocal { get; set; }

    /// <summary>
    /// Gets or sets the tasks, in the order of the network.
    /// </summary>
    public IReadOnlyList<ScheduledTask> Tasks { get; set; } = [];

    /// <summary>
    /// Gets or sets the phases, in the order of the network.
    /// </summary>
    public IReadOnlyList<ScheduledPhase> Phases { get; set; } = [];
}
