namespace CrestApps.OrchardCore.Testing.Simulation;

/// <summary>
/// How long the scheduler waits, in real time.
/// </summary>
public sealed class SimulationSchedulerOptions
{
    /// <summary>
    /// Gets or sets how long an actor may take to its next yield point before it counts as blocked by another one.
    /// </summary>
    public TimeSpan BlockedAfter { get; set; } = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// Gets or sets how long every actor may be blocked before the run fails.
    /// </summary>
    public TimeSpan StuckAfter { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets or sets how many steps a run may take before an actor counts as never ending.
    /// </summary>
    public int MaximumSteps { get; set; } = 100_000;
}
