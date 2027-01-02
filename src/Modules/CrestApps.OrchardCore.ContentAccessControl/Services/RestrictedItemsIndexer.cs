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

    // The runs that try an item that can't be indexed. It is skipped, and so hidden from the people allowed to see it, only
    // after the last one: the database may have been busy, or an index table missing.
    internal const int MaxFailedRuns = 5;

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
    /// Indexes again the roles of the published items of the given content types, or of every restricted type, a number of
    /// batches from where an earlier call got to: a type whose restriction was turned on gets its rows, one whose restriction
    /// was turned off loses them. Each item saved is queued for the search indexes, which copy it again into the AI knowledge
    /// bases built from them, with its new visibility.
    /// </summary>
    /// <remarks>
    /// An item is saved as it was read. Just before the batch is written, the items still published and latest as they
    /// were read are kept and the others left alone (deleted, unpublished, a draft discarded meanwhile), and each one is
    /// saved with a concurrency check, which catches an editor's save that checks concurrency too: such a batch is read
    /// again, and on the last try each item is read and saved on its own, skipping the ones that still conflict. A change
    /// made in the instant between that last check and the write, by a save that doesn't check concurrency, can still be
    /// overwritten. A batch with an item that can't be read or saved, such as one with a value another module's index
    /// can't hold, is indexed item by item too. The next runs try such a batch again, and the last of them logs and skips
    /// the items that still fail, unless all of them do.
    /// </remarks>
    /// <param name="contentTypes">The content types, or <see langword="null"/> for every restricted type.</param>
    /// <param name="include">Which items to index again, or <see langword="null"/> for all of them.</param>
    /// <param name="from">Where the last call got to.</param>
    /// <param name="maxBatches">The most batches to index.</param>
    /// <returns>
    /// Where it got to, and whether no item is left. When its <see cref="ReindexProgress.FailedRuns"/> isn't zero, an item of the
    /// next batch failed, and the batch is left for the next run.
    /// </returns>
    public async Task<(ReindexProgress Progress, bool Done)> IndexBatchesAsync(
        IReadOnlyCollection<string> contentTypes,
        Func<ContentTypeDefinition, ContentItem, Task<bool>> include,
        ReindexProgress from,
        int maxBatches)
    {
        var types = contentTypes?.ToArray() ?? (await _definitions.ListTypeDefinitionsAsync())
            .Where(ContentAccessRestriction.IsRestricted)
            .Select(type => type.Name)
            .ToArray();

        if (types.Length == 0)
        {
            return (from, true);
        }

        var progress = from;
        var count = 0;
        var done = false;

        for (var index = 0; index < maxBatches; index++)
        {
            if (await IndexBatchAsync(types, progress, include) is not { } batch)
            {
                done = true;

                break;
            }

            count += batch.Saved.Count;

            if (_indexingTasks is not null)
            {
                foreach (var contentItemId in batch.Saved)
                {
                    await _indexingTasks.CreateTaskAsync(new CreateIndexingTaskContext(contentItemId, ContentIndexingCategory, RecordIndexingTaskTypes.Update));
                }
            }

            if (batch.LastId is not { } lastId)
            {
                progress = progress with { FailedRuns = progress.FailedRuns + 1 };

                break;
            }

            progress = new ReindexProgress(lastId);
        }

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Content Access Control indexed the roles of {Count} restricted content items.", count);
        }

        return (progress, done);
    }

    // One batch after the given document, in its own session so a large site never holds every item at once; the session
    // gets the scoped index providers as Orchard's own does.
    private async Task<(long? LastId, List<string> Saved)?> IndexBatchAsync(string[] types, ReindexProgress progress, Func<ContentTypeDefinition, ContentItem, Task<bool>> include)
    {
        var afterId = progress.LastId;

        for (var attempt = 1; attempt < MaxAttempts; attempt++)
        {
            await using var session = CreateSession();

            try
            {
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
                    if (await IsIncludedAsync(item, include))
                    {
                        candidates.Add(item);
                    }
                }

                var current = await KeepCurrentAsync(candidates);

                foreach (var item in current)
                {
                    await session.SaveAsync(item, checkConcurrency: true);
                }

                await session.SaveChangesAsync();

                return (items[^1].Id, [.. current.Select(item => item.ContentItemId)]);
            }
            catch (ConcurrencyException)
            {
                // An item of the batch was saved meanwhile: read the batch again.
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // An item of the batch can't be read or saved, and it holds back only itself on its own.
                _logger.LogDebug(exception, "A batch of content items could not be indexed, so its items are indexed one by one.");

                break;
            }
        }

        return await IndexOneByOneAsync(types, progress, include);
    }

    private async Task<bool> IsIncludedAsync(ContentItem item, Func<ContentTypeDefinition, ContentItem, Task<bool>> include)
        => include is null || await include(await _definitions.GetTypeDefinitionAsync(item.ContentType), item);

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

    // Each item of the batch read and saved in its own session, so an item that keeps changing, or that can't be read or
    // saved at all, doesn't hold back the others. Returns no last document when the next run has to try the batch again.
    private async Task<(long? LastId, List<string> Saved)?> IndexOneByOneAsync(string[] types, ReindexProgress progress, Func<ContentTypeDefinition, ContentItem, Task<bool>> include)
    {
        var rows = await ListRowsAsync(types, progress.LastId);

        if (rows.Count == 0)
        {
            return null;
        }

        var saved = new List<string>();
        var failed = new List<(ContentItemIndex Row, Exception Exception)>();
        var changing = 0;

        foreach (var row in rows)
        {
            try
            {
                if (await IndexOneAsync(row, include))
                {
                    saved.Add(row.ContentItemId);
                }
            }
            catch (ConcurrencyException)
            {
                changing++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // A database that is gone fails this read too, which stops the batch: that isn't the item's fault, and the item
                // must not be skipped for it.
                await ListRowsAsync(types, progress.LastId);
                failed.Add((row, exception));
            }
        }

        if (failed.Count > 0 && progress.FailedRuns + 1 < MaxFailedRuns)
        {
            if (_logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning(
                    failed[0].Exception,
                    "Content Access Control could not index the roles of {Count} content items, the first of them '{ContentItemId}'. The next run tries again, up to {MaxRuns} runs.",
                    failed.Count,
                    failed[0].Row.ContentItemId,
                    MaxFailedRuns);
            }

            return (null, saved);
        }

        // When every item fails it may be the database, such as an index table that is missing, so none is skipped. A batch
        // that isn't full keeps no item waiting behind it.
        if (failed.Count == rows.Count)
        {
            throw new InvalidOperationException($"None of the {failed.Count} content items of a batch could be indexed, the first of them '{failed[0].Row.ContentItemId}'.", failed[0].Exception);
        }

        foreach (var (row, exception) in failed)
        {
            if (_logger.IsEnabled(LogLevel.Warning))
            {
                _logger.LogWarning(exception, "Content Access Control could not index the roles of the content item '{ContentItemId}' and skipped it; it is indexed when next saved.", row.ContentItemId);
            }
        }

        if (changing > 0 && _logger.IsEnabled(LogLevel.Warning))
        {
            _logger.LogWarning("Content Access Control could not index the roles of {Count} content items that kept changing; they are indexed when next saved.", changing);
        }

        return (rows[^1].DocumentId, saved);
    }

    private async Task<IReadOnlyList<ContentItemIndex>> ListRowsAsync(string[] types, long afterId)
    {
        await using var session = _store.CreateSession();

        return [.. await session.QueryIndex<ContentItemIndex>(index => index.Published && index.ContentType.IsIn(types) && index.DocumentId > afterId)
            .OrderBy(index => index.DocumentId)
            .Take(BatchSize)
            .ListAsync()];
    }

    // Returns whether the item was saved: it is left alone when it isn't asked for, or was unpublished or replaced meanwhile.
    private async Task<bool> IndexOneAsync(ContentItemIndex row, Func<ContentTypeDefinition, ContentItem, Task<bool>> include)
    {
        if (include is not null)
        {
            await using var reading = CreateSession();

            if (await reading.GetAsync<ContentItem>(row.DocumentId) is not { } read || !await IsIncludedAsync(read, include))
            {
                return false;
            }
        }

        await using var session = CreateSession();

        if (await session.GetAsync<ContentItem>(row.DocumentId) is not { } item || item.Published != row.Published || item.Latest != row.Latest)
        {
            return false;
        }

        await session.SaveAsync(item, checkConcurrency: true);
        await session.SaveChangesAsync();

        return true;
    }

    private ISession CreateSession()
    {
        var session = _store.CreateSession();
        session.RegisterIndexes([.. _indexProviders]);

        return session;
    }
}
