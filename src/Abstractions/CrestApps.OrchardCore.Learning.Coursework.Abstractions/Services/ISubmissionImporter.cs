namespace CrestApps.OrchardCore.Learning.Coursework.Services;

/// <summary>
/// Writes past submissions as they were: with their times, files, grade and feedback, from a recipe or from another
/// learning system. No rule of the coursework is applied, the progress of the learner doesn't change and nobody is told.
/// Use <see cref="ISubmissionService"/> instead when somebody hands in or grades now.
/// </summary>
public interface ISubmissionImporter
{
    /// <summary>
    /// Writes a submission in the current session.
    /// </summary>
    /// <param name="import">The submission and its files.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The stored submission, and whether it is new.</returns>
    Task<SubmissionImportResult> ImportAsync(SubmissionImport import, CancellationToken cancellationToken = default);
}
