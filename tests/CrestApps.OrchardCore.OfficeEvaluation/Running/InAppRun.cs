using CrestApps.OrchardCore.OfficeEvaluation.Grading;

namespace CrestApps.OrchardCore.OfficeEvaluation.Running;

/// <summary>
/// A task as an assistant of the site did it.
/// </summary>
/// <param name="Run">What is graded.</param>
/// <param name="ModelCalls">The calls of the model.</param>
/// <param name="Duration">How long the assistant took.</param>
/// <param name="ResetDuration">How long it took to set the company back before.</param>
/// <param name="Error">Why the conversation broke off, or <see langword="null"/>.</param>
/// <param name="InvalidReason">Why the run says nothing about the assistant, such as a provider that didn't answer, or <see langword="null"/>.</param>
public sealed record InAppRun(OfficeRun Run, IReadOnlyList<ModelCall> ModelCalls, TimeSpan Duration, TimeSpan ResetDuration, string Error, string InvalidReason);
