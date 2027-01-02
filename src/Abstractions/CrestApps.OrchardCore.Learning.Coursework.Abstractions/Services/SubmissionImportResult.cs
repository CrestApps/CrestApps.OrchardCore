using CrestApps.OrchardCore.Learning.Coursework.Models;

namespace CrestApps.OrchardCore.Learning.Coursework.Services;

/// <summary>
/// What <see cref="ISubmissionImporter"/> wrote.
/// </summary>
/// <param name="Submission">The stored submission.</param>
/// <param name="Created">Whether it is a new one.</param>
public sealed record SubmissionImportResult(Submission Submission, bool Created);
