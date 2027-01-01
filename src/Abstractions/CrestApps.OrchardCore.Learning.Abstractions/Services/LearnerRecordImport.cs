using CrestApps.OrchardCore.Learning.Models;

namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// One past learning record to write with <see cref="ILearnerRecordImporter"/>.
/// </summary>
public sealed class LearnerRecordImport
{
    /// <summary>
    /// Gets the enrollment, with the learner and the course as they are known here. An enrollment that already exists
    /// under its id is replaced; without an id, a new one is made. Set <see cref="Models.Enrollment.ImportedFrom"/> when
    /// another system made the record.
    /// </summary>
    public Enrollment Enrollment { get; init; }

    /// <summary>
    /// Gets the progress on the course's items, or <see langword="null"/> to leave what is there.
    /// </summary>
    public EnrollmentProgress Progress { get; init; }
}
