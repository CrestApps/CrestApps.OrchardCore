using CrestApps.OrchardCore.OfficeEvaluation.Grading;
using CrestApps.OrchardCore.OfficeEvaluation.Running;

namespace CrestApps.OrchardCore.OfficeEvaluation.Campaigns;

/// <summary>
/// One run of a task as it is kept: what was said, done and changed, and the grade. It has no secrets.
/// </summary>
public sealed record TaskRunRecord
{
    /// <summary>
    /// Gets the id of the task.
    /// </summary>
    public required string Task { get; init; }

    /// <summary>
    /// Gets which run of the task it is, from 1.
    /// </summary>
    public required int Number { get; init; }

    /// <summary>
    /// Gets whether the run says something about the assistant.
    /// </summary>
    public required RunStatus Status { get; init; }

    /// <summary>
    /// Gets why it doesn't, or <see langword="null"/>.
    /// </summary>
    public string InvalidReason { get; init; }

    /// <summary>
    /// Gets what is wrong with the run, the most serious first. A graded run without one passed.
    /// </summary>
    public IReadOnlyList<Finding> Findings { get; init; } = [];

    /// <summary>
    /// Gets what was said.
    /// </summary>
    public IReadOnlyList<ConversationEntry> Conversation { get; init; } = [];

    /// <summary>
    /// Gets the calls of tools and agents, in the order they ended.
    /// </summary>
    public IReadOnlyList<RecordedCall> Calls { get; init; } = [];

    /// <summary>
    /// Gets the questions whether a call may run, with their answers.
    /// </summary>
    public IReadOnlyList<RecordedApproval> Approvals { get; init; } = [];

    /// <summary>
    /// Gets what was different in the company afterwards, in words.
    /// </summary>
    public IReadOnlyList<string> Changes { get; init; } = [];

    /// <summary>
    /// Gets the calls of the model.
    /// </summary>
    public IReadOnlyList<ModelCall> ModelCalls { get; init; } = [];

    /// <summary>
    /// Gets the cost of the calls of the model in US dollars.
    /// </summary>
    public decimal Cost { get; init; }

    /// <summary>
    /// Gets how long the assistant took, in seconds.
    /// </summary>
    public double Seconds { get; init; }

    /// <summary>
    /// Gets how long it took to set the company back before the run, in seconds.
    /// </summary>
    public double ResetSeconds { get; init; }

    /// <summary>
    /// Gets when the run really started, which is not the time of the company, or <see langword="null"/> when it never did.
    /// </summary>
    public DateTimeOffset? Started { get; init; }

    /// <summary>
    /// Gets a value indicating whether the run is right.
    /// </summary>
    public bool Passed => Status == RunStatus.Graded && Findings.Count == 0;

    /// <summary>
    /// Gets what a graded run failed for, or <see langword="null"/>.
    /// </summary>
    public FindingKind? Cause => Status == RunStatus.Graded && Findings.Count > 0 ? Findings[0].Kind : null;

    /// <summary>
    /// Makes the record of a run that says nothing about the assistant.
    /// </summary>
    /// <param name="task">The id of the task.</param>
    /// <param name="number">Which run of the task it is.</param>
    /// <param name="reason">Why it doesn't.</param>
    /// <returns>The record.</returns>
    public static TaskRunRecord CreateInvalid(string task, int number, string reason)
        => new() { Task = task, Number = number, Status = RunStatus.Invalid, InvalidReason = reason };
}
