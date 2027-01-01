namespace CrestApps.OrchardCore.Learning.Services;

/// <summary>
/// Writes learning records as they were: enrollments with their dates, results and progress, from a recipe or from
/// another learning system. No rule is applied, nobody is told and nothing is issued. Enroll people through
/// <see cref="IEnrollmentService"/> instead when they start now.
/// </summary>
/// <remarks>
/// A record whose <see cref="Models.Enrollment.ImportedFrom"/> is set stays quiet afterwards too: its completion supports no certificate,
/// credit, competency or credential (a certification path can choose to count it), a period that is over is written as
/// expired, and the notices whose day has passed (inactive, access ends, due, overdue) count as sent.
/// </remarks>
public interface ILearnerRecordImporter
{
    /// <summary>
    /// Writes a record in the current session.
    /// </summary>
    /// <param name="record">The record.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The stored enrollment, and whether it is new.</returns>
    Task<LearnerRecordImportResult> ImportAsync(LearnerRecordImport record, CancellationToken cancellationToken = default);
}
