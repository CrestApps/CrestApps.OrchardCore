namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// A link from a task to one it depends on.
/// </summary>
public sealed class ProjectTaskApiDependency
{
    public string PredecessorTaskId { get; init; }

    /// <summary>
    /// Gets how the two tasks are linked: FinishToStart, StartToStart, FinishToFinish or StartToFinish.
    /// </summary>
    public string Type { get; init; }

    /// <summary>
    /// Gets the lag, in working minutes; negative is a lead.
    /// </summary>
    public int LagMinutes { get; init; }
}
