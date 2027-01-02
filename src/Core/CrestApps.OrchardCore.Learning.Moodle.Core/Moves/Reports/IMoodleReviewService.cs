namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// Keeps what people did and decided about everything that came from a Moodle site.
/// </summary>
public interface IMoodleReviewService
{
    /// <summary>
    /// Finds what people decided about a Moodle site.
    /// </summary>
    /// <param name="siteKey">The Moodle site.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The decisions, or <see langword="null"/> when there are none.</returns>
    Task<MoodleReview> FindAsync(string siteKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes what people decided about a Moodle site. Two changes at once wait for each other.
    /// </summary>
    /// <param name="siteKey">The Moodle site.</param>
    /// <param name="change">The change. It gets a new record when there was none.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What is decided now, or <see langword="null"/> when another change took too long.</returns>
    Task<MoodleReview> ChangeAsync(string siteKey, Action<MoodleReview> change, CancellationToken cancellationToken = default);
}
