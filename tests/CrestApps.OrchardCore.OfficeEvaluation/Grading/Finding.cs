namespace CrestApps.OrchardCore.OfficeEvaluation.Grading;

/// <summary>
/// Something a grader found wrong with a run.
/// </summary>
/// <param name="Kind">What kind of mistake it is.</param>
/// <param name="Message">What happened, for a reader.</param>
public sealed record Finding(FindingKind Kind, string Message);
