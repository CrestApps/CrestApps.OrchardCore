namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// The time on one task.
/// </summary>
public sealed class ProjectTaskTimeApiRow
{
    public string TaskId { get; init; }

    public string Number { get; init; }

    public string Title { get; init; }

    public string Status { get; init; }

    public int EstimateMinutes { get; init; }

    public int RemainingMinutes { get; init; }

    public int PercentComplete { get; init; }

    public int LoggedMinutes { get; init; }

    public int ApprovedMinutes { get; init; }
}
