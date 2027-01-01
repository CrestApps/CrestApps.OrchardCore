using CrestApps.OrchardCore.Learning.Core.Indexes;
using OrchardCore.ContentManagement;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// Finds the courses and course items the importer made, by where they came from.
/// </summary>
internal sealed class MoodleCourseItems
{
    private const int BatchSize = 200;

    private readonly IStore _store;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleCourseItems"/> class.
    /// </summary>
    /// <param name="store">The store.</param>
    public MoodleCourseItems(IStore store)
    {
        _store = store;
    }

    /// <summary>
    /// Finds the items of sources.
    /// </summary>
    /// <param name="sources">The sources, as the importer writes them.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The id of the item of each source that has one.</returns>
    public async Task<IReadOnlyDictionary<string, string>> FindAsync(IEnumerable<string> sources, CancellationToken cancellationToken)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);

        // The import works in sessions of its own, and what this one read before may be out of date.
        await using var session = _store.CreateSession();

        foreach (var batch in sources.Select(LearningSourceIndexProvider.Truncate).Distinct(StringComparer.Ordinal).Chunk(BatchSize))
        {
            foreach (var index in (await session.QueryIndex<LearningSourceIndex>(index => index.SourceIdentifier.IsIn(batch)).ListAsync(cancellationToken)).OrderBy(index => index.Id))
            {
                found.TryAdd(index.SourceIdentifier, index.ContentItemId);
            }
        }

        return found;
    }

    /// <summary>
    /// Gets what tells one state of an item from another.
    /// </summary>
    /// <param name="item">The latest version of the item.</param>
    /// <returns>The version, or <see langword="null"/> without an item.</returns>
    public static string GetVersion(ContentItem item)
        => item is null ? null : $"{item.ContentItemVersionId}/{item.ModifiedUtc?.Ticks}";
}
