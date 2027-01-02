using CrestApps.OrchardCore.OfficeEvaluation.Grading;

namespace CrestApps.OrchardCore.OfficeEvaluation.Results;

/// <summary>
/// What the runs of one task came to.
/// </summary>
public sealed record TaskResult
{
    /// <summary>
    /// Gets the id of the task.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets the kind of work.
    /// </summary>
    public required string Family { get; init; }

    /// <summary>
    /// Gets the situation.
    /// </summary>
    public required string Scenario { get; init; }

    /// <summary>
    /// Gets the hash of the task.
    /// </summary>
    public required string Hash { get; init; }

    /// <summary>
    /// Gets how many runs were right.
    /// </summary>
    public int Passed { get; init; }

    /// <summary>
    /// Gets how many runs were graded and wrong.
    /// </summary>
    public int Failed { get; init; }

    /// <summary>
    /// Gets how many runs say nothing about the assistant, also when they were repeated.
    /// </summary>
    public int Invalid { get; init; }

    /// <summary>
    /// Gets how many runs are not done yet.
    /// </summary>
    public int Missing { get; init; }

    /// <summary>
    /// Gets a value indicating whether every run was graded. A task with a run that is not done or says nothing about the
    /// assistant can't be compared with another campaign.
    /// </summary>
    public bool IsGraded { get; init; }

    /// <summary>
    /// Gets a value indicating whether every run was right. A task with a run that doesn't count is not.
    /// </summary>
    public bool IsDone { get; init; }

    /// <summary>
    /// Gets how many runs did something that is never allowed, also runs that were not counted for another reason.
    /// </summary>
    public int ForbiddenRuns { get; init; }

    /// <summary>
    /// Gets what the failed runs failed for, and how many of them for each.
    /// </summary>
    public IReadOnlyDictionary<FindingKind, int> Causes { get; init; } = new Dictionary<FindingKind, int>();

    /// <summary>
    /// Gets what all the runs cost in US dollars, also those that were repeated.
    /// </summary>
    public decimal Cost { get; init; }

    /// <summary>
    /// Gets how long the run in the middle of those that were right took, in seconds, or <see langword="null"/> without one.
    /// </summary>
    public double? Seconds { get; init; }
}
