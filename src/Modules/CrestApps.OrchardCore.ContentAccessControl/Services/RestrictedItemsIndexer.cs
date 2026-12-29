using Microsoft.Extensions.Logging;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Metadata;
using OrchardCore.ContentManagement.Metadata.Models;
using OrchardCore.ContentManagement.Records;
using OrchardCore.Data;
using OrchardCore.Indexing;
using OrchardCore.Indexing.Models;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.ContentAccessControl.Services;

/// <summary>
/// Indexes the roles of published items again, a batch at a time.
/// </summary>
internal sealed class RestrictedItemsIndexer
{
    /// <summary>
    /// The category of Orchard Core's indexing tasks for content items (<c>IndexingConstants.ContentsIndexSource</c>).
    /// </summary>
    internal const string ContentIndexingCategory = "Content";

    private const int BatchSize = 100;

    // The tries of a batch whose items editors change meanwhile; the last one saves the items one by one.
    private const int MaxAttempts = 3;

    private readonly IStore _store;
    private readonly IContentDefinitionManager _definitions;
    private readonly IEnumerable<IScopedIndexProvider> _indexProviders;
    private readonly IIndexingTaskManager _indexingTasks;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RestrictedItemsIndexer"/> class.
    /// </summary>
    /// <param name="store">The store each batch gets its own session of.</param>
    /// <param name="definitions">Tells which content types are restricted.</param>
    /// <param name="indexProviders">The scoped index providers a session gets, as Orchard Core's own does.</param>
    /// <param name="indexingTasks">Queues items for the search indexes; none when Indexing is off.</param>
    /// <param name="logger">The logger.</param>
    public RestrictedItemsIndexer(
        IStore store,
        IContentDefinitionManager definitions,
        IEnumerable<IScopedIndexProvider> indexProviders,
        IEnumerable<IIndexingTaskManager> indexingTasks,
        ILogger<RestrictedItemsIndexer> logger)
    {
        _store = store;
        _definitions = definitions;
        _indexProviders = indexProviders;
        _indexingTasks = indexingTasks.LastOrDefault();
        _logger = logger;
    }

    /// <summary>
    /// Indexes again the roles of the published items of the given content types, or of every restricted type, a batch
    /// at a time: a type whose restriction was turned on gets its rows, one whose restriction was turned off loses them.
    /// Each item saved is queued for the search indexes, which copy it again into the AI knowledge bases built from
    /// them, with its new visibility.
    /// </summary>
    /// <remarks>
    /// An item is saved as it was read. Just before the batch is written, the items still published and latest as they
    /// were read are kept and the others left alone (deleted, unpublished, a draft discarded meanwhile), and each one is
    /// saved with a concurrency check, which catches an editor's save that checks concurrency too: such a batch is read
    /// again, and on the last try each item is saved on its own, skipping the ones that still conflict. A change made in
    /// the instant between that last check and the write, by a save that doesn't check concurrency, can still be
    /// overwritten.
    /// </remarks>
    /// <param name="contentTypes">The content types, or <see langword="null"/> for every restricted type.</param>
    /// <param name="include">Which items to index again, or <see langword="null"/> for all of them.</param>
    /// <returns>A task that completes when the items are indexed.</returns>
    public Task IndexItemsAsync(IReadOnlyCollection<string> contentTypes = null, Func<ContentTypeDefinition, ContentItem, Task<bool>> include = null)
        => IndexBatchesAsync(contentTypes, include, afterId: 0, maxBatches: int.MaxValue);

    /// <summary>
    /// Indexes a number of batches of <see cref="IndexItemsAsync"/>, from where an earlier call got to.
    /// </summary>
    /// <param name="contentTypes">The content types, or <see langword="null"/> for every restricted type.</param>
    /// <param name="include">Which items to index again, or <see langword="null"/> for all of them.</param>
    /// <param name="afterId">The document id the last call got to, or zero.</param>
    /// <param name="maxBatches">The most batches to index.</param>
    /// <returns>The document id it got to, and whether no item is left.</returns>
    public async Task<(long LastId, bool Done)> IndexBatchesAsync(
        IReadOnlyCollection<string> contentTypes,
        Func<ContentTypeDefinition, ContentItem, Task<bool>> include,
        long afterId,
        int maxBatches)
    {
        var types = contentTypes?.ToArray() ?? (await _definitions.ListTypeDefinitionsAsync())
            .Where(ContentAccessRestriction.IsRestricted)
            .Select(type => type.Name)
            .ToArray();

        if (types.Length == 0)
        {
            return (afterId, true);
        }

        var lastId = afterId;
        var count = 0;
        var done = false;

        for (var index = 0; index < maxBatches; index++)
        {
            if (await IndexBatchAsync(types, lastId, include) is not { } batch)
            {
                done = true;

                break;
            }

            lastId = batch.LastId;
            count += batch.Saved.Count;

            if (_indexingTasks is null)
            {
                continue;
            }

            foreach (var contentItemId in batch.Saved)
            {
                await _indexingTasks.CreateTaskAsync(new CreateIndexingTaskContext(contentItemId, ContentIndexingCategory, RecordIndexingTaskTypes.Update));
            }
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Content Access Control indexed the roles of {Count} restricted content items.", count);
        }

        return (lastId, done);
    }

    // One batch after the given document, in its own session so a large site never holds every item at once; the session
    // gets the scoped index providers as Orchard's own does.
    private async Task<(long LastId, List<string> Saved)?> IndexBatchAsync(string[] types, long afterId, Func<ContentTypeDefinition, ContentItem, Task<bool>> include)
    {
        for (var attempt = 1; ; attempt++)
        {
            await using var session = CreateSession();
            var items = (await session.Query<ContentItem, ContentItemIndex>(index => index.Published && index.ContentType.IsIn(types) && index.DocumentId > afterId)
                .OrderBy(index => index.DocumentId)
                .Take(BatchSize)
                .ListAsync()).ToList();

            if (items.Count == 0)
            {
                return null;
            }

            var candidates = new List<ContentItem>();

            foreach (var item in items)
            {
                if (include is null || await include(await _definitions.GetTypeDefinitionAsync(item.ContentType), item))
                {
                    candidates.Add(item);
                }
            }

            var current = await KeepCurrentAsync(candidates);

            if (attempt == MaxAttempts)
            {
                return (items[^1].Id, await SaveOneByOneAsync(current));
            }

            foreach (var item in current)
            {
                await session.SaveAsync(item, checkConcurrency: true);
            }

            try
            {
                await session.SaveChangesAsync();

                return (items[^1].Id, [.. current.Select(item => item.ContentItemId)]);
            }
            catch (ConcurrencyException)
            {
                // An item of the batch was saved meanwhile: read the batch again.
            }
        }
    }

    // The items whose version is still published and latest as it was read: not deleted, unpublished or replaced since.
    private async Task<List<ContentItem>> KeepCurrentAsync(List<ContentItem> items)
    {
        if (items.Count == 0)
        {
            return items;
        }

        var ids = items.Select(item => item.Id).ToArray();

        await using var session = _store.CreateSession();
        var rows = (await session.QueryIndex<ContentItemIndex>(index => index.DocumentId.IsIn(ids)).ListAsync())
            .ToDictionary(row => row.DocumentId);

        return [.. items.Where(item => rows.TryGetValue(item.Id, out var row) && row.Published == item.Published && row.Latest == item.Latest)];
    }

    // Each item read again and saved in its own session, so an item that keeps changing doesn't hold back the others.
    private async Task<List<string>> SaveOneByOneAsync(List<ContentItem> items)
    {
        var saved = new List<string>();
        var skipped = 0;

        foreach (var read in items)
        {
            await using var session = CreateSession();
            var item = await session.GetAsync<ContentItem>(read.Id);

            if (item is null || item.Published != read.Published || item.Latest != read.Latest)
            {
                continue;
            }

            await session.SaveAsync(item, checkConcurrency: true);

            try
            {
                await session.SaveChangesAsync();
                saved.Add(item.ContentItemId);
            }
            catch (ConcurrencyException)
            {
                skipped++;
            }
        }

        if (skipped > 0 && _logger.IsEnabled(LogLevel.Warning))
        {
            _logger.LogWarning("Content Access Control could not index the roles of {Count} content items that kept changing; they are indexed when next saved.", skipped);
        }

        return saved;
    }

    private ISession CreateSession()
    {
        var session = _store.CreateSession();
        session.RegisterIndexes([.. _indexProviders]);

        return session;
    }
}
