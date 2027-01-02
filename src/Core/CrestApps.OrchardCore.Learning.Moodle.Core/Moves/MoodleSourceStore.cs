using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Keeps the sources in YesSql.
/// </summary>
public sealed class MoodleSourceStore : DocumentCatalog<MoodleSource, MoodleSourceIndex>, IMoodleSourceStore
{
    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSourceStore"/> class.
    /// </summary>
    /// <param name="session">The YesSql session.</param>
    public MoodleSourceStore(ISession session)
        : base(session)
    {
        CollectionName = MoodleConstants.MoveCollectionName;
    }

    /// <summary>
    /// Gets a value indicating whether two saves of one source from different requests conflict, so two uploads at once
    /// don't lose a file.
    /// </summary>
    protected override bool CheckConcurrency => true;

    /// <inheritdoc/>
    public async Task<(int Count, IReadOnlyList<MoodleSource> Items)> PageNewestAsync(int skip, int take, CancellationToken cancellationToken = default)
    {
        var query = Session.Query<MoodleSource, MoodleSourceIndex>(collection: CollectionName);
        var count = await query.CountAsync(cancellationToken);
        var sources = await query
            .OrderByDescending(index => index.CreatedUtc)
            .ThenByDescending(index => index.ItemId)
            .Skip(skip)
            .Take(take)
            .ListAsync(cancellationToken);

        return (count, [.. sources]);
    }

    /// <inheritdoc/>
    public async Task<MoodleSource> FindForPackagesAsync(string siteKey, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(siteKey);

        var sources = await Session.Query<MoodleSource, MoodleSourceIndex>(index => index.SiteKey == siteKey, collection: CollectionName)
            .OrderByDescending(index => index.CreatedUtc)
            .ListAsync(cancellationToken);

        return sources.FirstOrDefault(source => source.Files.Count == 0);
    }
}
