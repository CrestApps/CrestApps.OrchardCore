using CrestApps.OrchardCore.OfficeEvaluation.Grading;

namespace CrestApps.OrchardCore.OfficeEvaluation.Results;

/// <summary>
/// A run that was graded and wrong.
/// </summary>
/// <param name="Task">The id of the task.</param>
/// <param name="Number">Which run of the task it is.</param>
/// <param name="Cause">What it failed for.</param>
/// <param name="Text">What the grader says about it.</param>
public sealed record FailedRun(string Task, int Number, FindingKind Cause, string Text);
