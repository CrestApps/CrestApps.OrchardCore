using CrestApps.Core.Services;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Keeps the sources.
/// </summary>
public interface IMoodleSourceStore : ICatalog<MoodleSource>
{
    /// <summary>
    /// Returns a page of the sources, newest first.
    /// </summary>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to return.</param>
    /// <param name="cancellationToken">A token to cancel the query.</param>
    /// <returns>How many there are, and the page of them.</returns>
    Task<(int Count, IReadOnlyList<MoodleSource> Items)> PageNewestAsync(int skip, int take, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finds the move that the packages of a Moodle site go in: one that has some, or whose files were deleted.
    /// </summary>
    /// <param name="siteKey">The key of the Moodle site.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The newest such move, or <see langword="null"/>.</returns>
    Task<MoodleSource> FindForPackagesAsync(string siteKey, CancellationToken cancellationToken = default);
}
