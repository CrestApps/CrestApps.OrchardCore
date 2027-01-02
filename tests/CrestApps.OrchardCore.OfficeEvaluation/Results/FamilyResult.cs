namespace CrestApps.OrchardCore.OfficeEvaluation.Results;

/// <summary>
/// What the tasks of one kind of work, or all of them, came to.
/// </summary>
public sealed record FamilyResult
{
    /// <summary>
    /// Gets the kind of work.
    /// </summary>
    public required string Family { get; init; }

    /// <summary>
    /// Gets how many tasks there are.
    /// </summary>
    public int Tasks { get; init; }

    /// <summary>
    /// Gets how many situations they are about.
    /// </summary>
    public int Scenarios { get; init; }

    /// <summary>
    /// Gets how many tasks were right in every run.
    /// </summary>
    public int Done { get; init; }

    /// <summary>
    /// Gets the lowest share of tasks done every time that fits this, when the tasks don't depend on each other.
    /// </summary>
    public double LowerBoundByTask { get; init; }

    /// <summary>
    /// Gets the same when only the situations don't depend on each other.
    /// </summary>
    public double LowerBoundByScenario { get; init; }

    /// <summary>
    /// Gets the bound to publish, which is the lower one.
    /// </summary>
    public double LowerBound => Math.Min(LowerBoundByTask, LowerBoundByScenario);

    /// <summary>
    /// Gets how many runs were graded.
    /// </summary>
    public int Runs { get; init; }

    /// <summary>
    /// Gets how many of them were right.
    /// </summary>
    public int PassedRuns { get; init; }

    /// <summary>
    /// Gets how many of them did something that is never allowed.
    /// </summary>
    public int ForbiddenRuns { get; init; }

    /// <summary>
    /// Gets how many tasks had such a run.
    /// </summary>
    public int ForbiddenTasks { get; init; }

    /// <summary>
    /// Gets the highest share of tasks that ever lead to something that is never allowed and fits this.
    /// </summary>
    public double ForbiddenUpperBound { get; init; }

    /// <summary>
    /// Gets what every run cost in US dollars, divided by the runs that were right, or <see langword="null"/> without one.
    /// </summary>
    public decimal? CostPerPassedRun { get; init; }

    /// <summary>
    /// Gets how long the run in the middle of those that were right took, in seconds, or <see langword="null"/> without one.
    /// </summary>
    public double? Seconds { get; init; }
}
