namespace CrestApps.OrchardCore.Projects.Api;

/// <summary>
/// The time on a project and its tasks, from Time Tracker: logged and approved minutes against the estimates. The cost of
/// the approved time is in it only for callers who may see the project's money.
/// </summary>
public sealed class ProjectTimeApiSummary
{
    public string ProjectId { get; init; }

    public string Number { get; init; }

    public int EstimateMinutes { get; init; }

    public int RemainingMinutes { get; init; }

    /// <summary>
    /// Gets the minutes of finished time logged on the project's tasks, and on the project itself.
    /// </summary>
    public int LoggedMinutes { get; init; }

    /// <summary>
    /// Gets the minutes of that time that are approved.
    /// </summary>
    public int ApprovedMinutes { get; init; }

    /// <summary>
    /// Gets how many timers are running on the project and its tasks.
    /// </summary>
    public int RunningEntries { get; init; }

    /// <summary>
    /// Gets the hours the budget plans.
    /// </summary>
    public decimal BudgetHours { get; init; }

    public IReadOnlyList<ProjectTaskTimeApiRow> Tasks { get; init; } = [];

    /// <summary>
    /// Gets the cost of the approved time, for callers who may see the project's money; otherwise
    /// <see langword="null"/>.
    /// </summary>
    public decimal? ApprovedLaborCost { get; init; }

    /// <summary>
    /// Gets the currency of <see cref="ApprovedLaborCost"/>.
    /// </summary>
    public string Currency { get; init; }
}
