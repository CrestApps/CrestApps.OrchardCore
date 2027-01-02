namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// A phase of a project, with the dates and effort rolled up from its tasks.
/// </summary>
public sealed class ProjectApiPhase
{
    public string Id { get; init; }

    public string Name { get; init; }

    public int Order { get; init; }

    public string ParentPhaseId { get; init; }

    public bool Completed { get; init; }

    public DateTime? StartUtc { get; init; }

    public DateTime? FinishUtc { get; init; }

    public int EffortMinutes { get; init; }
}
