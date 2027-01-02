using System.Diagnostics;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using YesSql;

namespace CrestApps.OrchardCore.YesSql.Core.Migrations;

/// <summary>
/// Maps the index rows of every catalog record again, a page at a time, so the columns a later migration added to an
/// index table are filled in for the records saved before it.
/// </summary>
/// <remarks>
/// Run it from an <see cref="IResumableStep"/> the migration that adds the columns requests through
/// <see cref="ResumableSteps"/>, not inside the migration (mapping every record again during activation would
/// hold up the tenant) and not from a deferred task (a failure there is swallowed and nothing runs it again). Records are
/// saved straight through a session of the store rather than through their store, so no store handler runs. Each page is
/// saved in a session of its own: a record that fails to be mapped again cancels only its page's session, and that page is
/// then saved again one record at a time, so the failing record is logged and skipped and every other record is still
/// indexed. Records are saved with YesSql's version check, so a record live traffic saved after the backfill read it is
/// never overwritten with the older copy; that save already mapped its index rows again, so the record is skipped.
/// </remarks>
public static class CatalogIndexBackfill
{
    /// <summary>
    /// The number of records saved again in each page.
    /// </summary>
    public const int DefaultPageSize = 200;

    /// <summary>
    /// The number of records a resumable step visits in one run, which is once a minute.
    /// </summary>
    public const int DefaultBatchSize = 1000;

    // How long one run of a step visits records: the first one holds up the tenant's activation, which requests wait for up to
    // 30 seconds, and one upgrade can start several steps.
    private static readonly TimeSpan _maxBatchTime = TimeSpan.FromSeconds(4);

    // How often a record is read again because live traffic saved it at the same moment.
    private const int MaxAttempts = 3;

    // On how many runs of a step the same record may fail before it is skipped.
    private const int MaxFailedRuns = 3;

    // The step's data that names the record its last run stopped at, after the number of runs that did.
    private const string FailedRecordKey = "FailedRecord";

    private static readonly MethodInfo _isAfter = typeof(CatalogIndexBackfill).GetMethod(nameof(IsAfter), BindingFlags.NonPublic | BindingFlags.Static);

    /// <summary>
    /// Saves every record of a catalog again, which maps its index rows again. A record that fails to be mapped again is
    /// logged and skipped; it keeps its old index rows until it is next saved.
    /// </summary>
    /// <typeparam name="TRecord">The type of record.</typeparam>
    /// <typeparam name="TIndex">An index of the record that has a row for every record.</typeparam>
    /// <param name="session">A session of the store the records are in; each page is saved in a new session of it.</param>
    /// <param name="collection">The collection the records are stored in.</param>
    /// <param name="pageSize">The number of records saved again in each page.</param>
    /// <param name="logger">The logger a record that fails to be mapped again is logged to.</param>
    /// <param name="filter">The records to save again, by their index row, or <see langword="null"/> for every record.</param>
    /// <returns>The number of records saved again.</returns>
    public static async Task<int> ReindexAsync<TRecord, TIndex>(ISession session, string collection, int pageSize = DefaultPageSize, ILogger logger = null, Expression<Func<TIndex, bool>> filter = null)
        where TRecord : CatalogItem
        where TIndex : CatalogItemIndex
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pageSize);

        logger ??= NullLogger.Instance;

        var total = 0;

        // Paged by key (the item ID, which saving does not change): each page starts after the last record of the page
        // before. Paging with Skip would move a page forward whenever live traffic takes a record out of the filter (an
        // order paid meanwhile), and the first record that should have been read would never be indexed again.
        string after = null;

        while (true)
        {
            var (count, saved, last) = await ReindexPageAsync<TRecord, TIndex>(session.Store, collection, filter, after, pageSize, logger);

            total += saved;

            if (count < pageSize)
            {
                return total;
            }

            after = last;
        }
    }

    /// <summary>
    /// Visits the next batch of a catalog's records for a resumable step, in the order of their item IDs, and saves the
    /// ones the visit says to save, which also maps their index rows again. The step's cursor keeps the last record
    /// visited, so a step that is stopped goes on from there.
    /// </summary>
    /// <typeparam name="TRecord">The type of record.</typeparam>
    /// <typeparam name="TIndex">An index of the record that has a row for every record.</typeparam>
    /// <param name="session">A session of the store the records are in; each record is read and saved in a new session of it.</param>
    /// <param name="collection">The collection the records are stored in.</param>
    /// <param name="context">The step's context, whose cursor is moved.</param>
    /// <param name="visit">Changes a record, or only reads it, and returns whether to save it. It can be called more than
    /// once for a record, each time with the record as it is stored then.</param>
    /// <param name="logger">The logger a record that fails is logged to.</param>
    /// <param name="filter">The records to visit, by their index row, or <see langword="null"/> for every record.</param>
    /// <param name="batchSize">The number of records to visit.</param>
    /// <param name="maxTime">How long to visit records, or <see langword="null"/> for 4 seconds. One is always visited.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when no record is left, which is what the step returns.</returns>
    /// <remarks>
    /// Each record is read right before it is saved, in a session of its own, so what someone saves meanwhile is kept: where
    /// the record's store saves with YesSql's version check, a save that lands in between is noticed and the record is
    /// visited again; where it doesn't, only the moment between that read and that save is left. A record whose stored
    /// content can't be read is logged and skipped at once. Any other failure may be the moment's and not the record's (a
    /// lock, a failover, keys that can't be read), so the batch stops at that record and the next run tries it again; only a
    /// record that failed on three runs is logged and skipped, so it never holds up the records after it for good.
    /// </remarks>
    public static Task<bool> RunBatchAsync<TRecord, TIndex>(
        ISession session,
        string collection,
        ResumableStepContext context,
        Func<TRecord, bool> visit,
        ILogger logger,
        Expression<Func<TIndex, bool>> filter = null,
        int batchSize = DefaultBatchSize,
        TimeSpan? maxTime = null,
        CancellationToken cancellationToken = default)
        where TRecord : CatalogItem
        where TIndex : CatalogItemIndex
    {
        ArgumentNullException.ThrowIfNull(visit);

        return RunBatchAsync<TRecord, TIndex>(session, collection, context, (record, _) => ValueTask.FromResult(visit(record)), logger, filter, batchSize, maxTime, cancellationToken);
    }

    /// <summary>
    /// Visits the next batch of a catalog's records for a resumable step, in the order of their item IDs, and saves the
    /// ones the visit says to save, which also maps their index rows again. The step's cursor keeps the last record
    /// visited, so a step that is stopped goes on from there.
    /// </summary>
    /// <typeparam name="TRecord">The type of record.</typeparam>
    /// <typeparam name="TIndex">An index of the record that has a row for every record.</typeparam>
    /// <param name="session">A session of the store the records are in; each record is read and saved in a new session of it.</param>
    /// <param name="collection">The collection the records are stored in.</param>
    /// <param name="context">The step's context, whose cursor is moved.</param>
    /// <param name="visit">Changes a record, or only reads it, and returns whether to save it. It can be called more than
    /// once for a record, each time with the record as it is stored then.</param>
    /// <param name="logger">The logger a record that fails is logged to.</param>
    /// <param name="filter">The records to visit, by their index row, or <see langword="null"/> for every record.</param>
    /// <param name="batchSize">The number of records to visit.</param>
    /// <param name="maxTime">How long to visit records, or <see langword="null"/> for 4 seconds. One is always visited.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns><see langword="true"/> when no record is left, which is what the step returns.</returns>
    /// <remarks>
    /// Each record is read right before it is saved, in a session of its own, so what someone saves meanwhile is kept: where
    /// the record's store saves with YesSql's version check, a save that lands in between is noticed and the record is
    /// visited again; where it doesn't, only the moment between that read and that save is left. A record whose stored
    /// content can't be read is logged and skipped at once. Any other failure may be the moment's and not the record's (a
    /// lock, a failover, keys that can't be read), so the batch stops at that record and the next run tries it again; only a
    /// record that failed on three runs is logged and skipped, so it never holds up the records after it for good.
    /// </remarks>
    public static async Task<bool> RunBatchAsync<TRecord, TIndex>(
        ISession session,
        string collection,
        ResumableStepContext context,
        Func<TRecord, CancellationToken, ValueTask<bool>> visit,
        ILogger logger,
        Expression<Func<TIndex, bool>> filter = null,
        int batchSize = DefaultBatchSize,
        TimeSpan? maxTime = null,
        CancellationToken cancellationToken = default)
        where TRecord : CatalogItem
        where TIndex : CatalogItemIndex
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(visit);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(batchSize);

        var started = Stopwatch.GetTimestamp();
        var store = session.Store;
        var itemIds = await ReadItemIdsAsync(store, collection, filter, context.Cursor, batchSize, cancellationToken);

        foreach (var itemId in itemIds)
        {
            try
            {
                await VisitOneAsync<TRecord, TIndex>(store, collection, itemId, visit, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var failedRuns = ex is JsonException ? MaxFailedRuns : CountFailedRuns(context, itemId);

                if (failedRuns < MaxFailedRuns)
                {
                    context.Data[FailedRecordKey] = string.Create(CultureInfo.InvariantCulture, $"{failedRuns}|{itemId}");
                    logger.LogWarning(ex, "The {RecordType} record {ItemId} could not be upgraded; it is tried again on the next run.", typeof(TRecord).Name, itemId);

                    return false;
                }

                logger.LogWarning(ex, "The {RecordType} record {ItemId} could not be upgraded and was skipped; it stays as it was.", typeof(TRecord).Name, itemId);
            }

            context.Data.Remove(FailedRecordKey);
            context.Cursor = itemId;

            if (Stopwatch.GetElapsedTime(started) >= (maxTime ?? _maxBatchTime))
            {
                return false;
            }
        }

        return itemIds.Length < batchSize;
    }

    // The runs a record failed on, this one included.
    private static int CountFailedRuns(ResumableStepContext context, string itemId)
        => context.Data.TryGetValue(FailedRecordKey, out var failed) &&
            failed.Split('|', 2) is [var runs, var failedItemId] &&
            failedItemId == itemId &&
            int.TryParse(runs, NumberStyles.None, CultureInfo.InvariantCulture, out var count)
                ? count + 1
                : 1;

    private static async Task<string[]> ReadItemIdsAsync<TIndex>(IStore store, string collection, Expression<Func<TIndex, bool>> filter, string after, int count, CancellationToken cancellationToken)
        where TIndex : CatalogItemIndex
    {
        await using var session = store.CreateSession();

        var query = session.QueryIndex<TIndex>(collection: collection);

        if (filter is not null)
        {
            query = query.Where(filter);
        }

        query = query.Where(string.IsNullOrEmpty(after) ? index => index.ItemId != null : ItemIdAfter<TIndex>(after));

        return [.. (await query.OrderBy(index => index.ItemId).Take(count).ListAsync(cancellationToken)).Select(index => index.ItemId)];
    }

    private static async Task VisitOneAsync<TRecord, TIndex>(IStore store, string collection, string itemId, Func<TRecord, CancellationToken, ValueTask<bool>> visit, CancellationToken cancellationToken)
        where TRecord : CatalogItem
        where TIndex : CatalogItemIndex
    {
        for (var attempt = 1; ; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await using var session = store.CreateSession();

            try
            {
                if (await session.Query<TRecord, TIndex>(index => index.ItemId == itemId, collection: collection).FirstOrDefaultAsync(cancellationToken) is { } record && await visit(record, cancellationToken))
                {
                    await session.SaveAsync(record, checkConcurrency: true, collection, cancellationToken);
                    await session.SaveChangesAsync(cancellationToken);
                }

                return;
            }
            catch (ConcurrencyException) when (attempt < MaxAttempts)
            {
                // Saved by live traffic since it was read here: it is read again, so that save is kept.
            }
        }
    }

    private static async Task<(int Count, int Saved, string Last)> ReindexPageAsync<TRecord, TIndex>(IStore store, string collection, Expression<Func<TIndex, bool>> filter, string after, int pageSize, ILogger logger)
        where TRecord : CatalogItem
        where TIndex : CatalogItemIndex
    {
        List<string> itemIds;

        await using (var page = store.CreateSession())
        {
            var query = page.Query<TRecord, TIndex>(collection: collection);

            if (filter is not null)
            {
                query = query.Where(filter);
            }

            if (after is not null)
            {
                query = query.Where(ItemIdAfter<TIndex>(after));
            }

            var records = (await query
                .OrderBy(index => index.ItemId)
                .Take(pageSize)
                .ListAsync()).ToList();

            itemIds = records.ConvertAll(record => record.ItemId);

            try
            {
                // With the version check: a record saved by live traffic since this page read it (an order paid by a
                // webhook) is not overwritten with the copy read here. Its page is then saved one record at a time.
                foreach (var record in records)
                {
                    await page.SaveAsync(record, checkConcurrency: true, collection);
                }

                await page.SaveChangesAsync();

                return (records.Count, records.Count, itemIds.LastOrDefault());
            }
            catch (ConcurrencyException)
            {
                // YesSql cancels a session whose save failed, so the page is saved again one record at a time, each read
                // again.
                if (logger.IsEnabled(LogLevel.Debug))
                {
                    logger.LogDebug("A record of a page of {RecordType} records was saved meanwhile; its records are indexed again one at a time.", typeof(TRecord).Name);
                }
            }
            catch (Exception ex)
            {
                // YesSql cancels a session whose save failed, so the page is saved again one record at a time.
                logger.LogWarning(ex, "A page of {RecordType} records could not be indexed again; its records are indexed again one at a time.", typeof(TRecord).Name);
            }
        }

        var saved = 0;

        foreach (var itemId in itemIds)
        {
            if (await ReindexOneAsync<TRecord, TIndex>(store, collection, itemId, logger))
            {
                saved++;
            }
        }

        return (itemIds.Count, saved, itemIds.LastOrDefault());
    }

    // index => index.ItemId > after, which C# can't write for strings: YesSql writes the comparison as SQL, so the database
    // compares the item IDs in the same order the pages are sorted in.
    private static Expression<Func<TIndex, bool>> ItemIdAfter<TIndex>(string after)
        where TIndex : CatalogItemIndex
    {
        var index = Expression.Parameter(typeof(TIndex), "index");
        var comparison = Expression.GreaterThan(
            Expression.Property(index, nameof(CatalogItemIndex.ItemId)),
            Expression.Constant(after, typeof(string)),
            liftToNull: false,
            _isAfter);

        return Expression.Lambda<Func<TIndex, bool>>(comparison, index);
    }

    // The method the comparison above names; YesSql translates the comparison to SQL and never calls it.
    private static bool IsAfter(string value, string after)
        => string.CompareOrdinal(value, after) > 0;

    private static async Task<bool> ReindexOneAsync<TRecord, TIndex>(IStore store, string collection, string itemId, ILogger logger)
        where TRecord : CatalogItem
        where TIndex : CatalogItemIndex
    {
        await using var session = store.CreateSession();

        try
        {
            if (await session.Query<TRecord, TIndex>(index => index.ItemId == itemId, collection: collection).FirstOrDefaultAsync() is not { } record)
            {
                return false;
            }

            await session.SaveAsync(record, checkConcurrency: true, collection);
            await session.SaveChangesAsync();

            return true;
        }
        catch (ConcurrencyException)
        {
            // Saved by live traffic since it was read here: that save mapped its index rows again, with the new columns.
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug("The {RecordType} record {ItemId} was saved meanwhile, which indexed it again.", typeof(TRecord).Name, itemId);
            }

            return false;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The {RecordType} record {ItemId} could not be indexed again and was skipped. It is indexed again when it is next saved.", typeof(TRecord).Name, itemId);

            return false;
        }
    }
}
