using CrestApps.OrchardCore.Learning.Models;

namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// What <see cref="ILearnerRecordImporter"/> wrote.
/// </summary>
/// <param name="Enrollment">The stored enrollment.</param>
/// <param name="Created">Whether it is a new one.</param>
public sealed record LearnerRecordImportResult(Enrollment Enrollment, bool Created);
