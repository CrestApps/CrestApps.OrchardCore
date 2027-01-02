using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Asks the questions of a move and keeps their answers.
/// </summary>
public interface IMoodleMappingService
{
    /// <summary>
    /// Makes the questions of a source and finds their answers.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The questions and answers.</returns>
    Task<MoodleResolvedAnswers> ResolveAsync(IMoodleRecordSource source, CancellationToken cancellationToken = default);

    /// <summary>
    /// Returns the newest saved answers of a Moodle site.
    /// </summary>
    /// <param name="siteKey">The key of the Moodle site.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The answers, or <see langword="null"/>.</returns>
    Task<MoodleMapping> GetLatestAsync(string siteKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves answers as a new version, next to the ones saved before. An empty answer takes the saved one away. Nothing is
    /// saved when nothing changed.
    /// </summary>
    /// <param name="siteKey">The key of the Moodle site.</param>
    /// <param name="answers">The answers.</param>
    /// <param name="userId">The id of the user who saves them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The newest version.</returns>
    Task<MoodleMapping> SaveAsync(string siteKey, IReadOnlyDictionary<string, string> answers, string userId, CancellationToken cancellationToken = default);
}
