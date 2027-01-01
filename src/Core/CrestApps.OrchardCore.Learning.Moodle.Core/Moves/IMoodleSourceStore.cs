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
}
