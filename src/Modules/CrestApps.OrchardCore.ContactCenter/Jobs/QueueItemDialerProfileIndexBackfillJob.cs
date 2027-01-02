using CrestApps.OrchardCore.ContactCenter.Core.Indexes;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Jobs;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Documents;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.ContactCenter.Jobs;

/// <summary>
/// Indexes the dialer profile of the queue items still in a queue that were saved before the queue item index carried
/// it, so the dialer queue inventory and the campaign summary read every item's stamped profile from the index.
/// </summary>
/// <remarks>
/// <para>
/// A queue item is indexed again whenever it is saved, so only the items nothing has touched since the upgrade need this,
/// and only those still waiting, reserved or assigned: a settled item is never read by those reports. It runs here
/// rather than in the migration that adds the column, because reading and re-saving every item of a large dialer load
/// during activation would hold up the tenant.
/// </para>
/// <para>
/// The pass is bounded per run and resumes from where it stopped, also after a restart. Once a pass finds nothing left
/// the job turns its schedule off.
/// </para>
/// </remarks>
public sealed class QueueItemDialerProfileIndexBackfillJob : OneTimeJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "QueueItemDialerProfileIndexBackfill";

    internal const string BackfillName = "QueueItemDialerProfileId";

    internal const int PageSize = 200;

    internal const int PagesPerRun = 25;

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromMinutes(5);

    /// <inheritdoc/>
    protected override string JobName => Name;

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<QueueItemDialerProfileIndexBackfillJob>("Contact center queue item dialer profile backfill");
        job.Description = LocalizationSource.Create<QueueItemDialerProfileIndexBackfillJob>("Indexes the dialer profile of queue items saved before the queue item index carried it.");
        job.Schedule = "* * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    protected override async Task<bool> ExecuteBatchAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var workManager = serviceProvider.GetRequiredService<IContactCenterFeatureWorkManager>();
        using var workLease = workManager.TryEnter(ContactCenterConstants.Feature.Queues);

        if (workLease is null)
        {
            run.SkipForLease();

            return false;
        }

        var state = await serviceProvider.GetRequiredService<IDocumentManager<ContactCenterBackfillState>>().GetOrCreateImmutableAsync();

        if (state.Completed.Contains(BackfillName))
        {
            return true;
        }

        var cursor = state.Cursors.GetValueOrDefault(BackfillName)?.DocumentId ?? 0;
        var finished = false;
        var store = serviceProvider.GetRequiredService<IStore>();
        var logger = serviceProvider.GetRequiredService<ILogger<QueueItemDialerProfileIndexBackfillJob>>();
        var reindexed = 0;

        for (var page = 0; page < PagesPerRun; page++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await using var session = store.CreateSession();

            var rows = (await session.QueryIndex<QueueItemIndex>(index =>
                    index.DialerProfileId == null &&
                    (index.Status == QueueItemStatus.Waiting ||
                        index.Status == QueueItemStatus.Reserved ||
                        index.Status == QueueItemStatus.Assigned) &&
                    index.DocumentId > cursor,
                    collection: ContactCenterStorage.CollectionName)
                .OrderBy(index => index.DocumentId)
                .Take(PageSize)
                .ListAsync(cancellationToken))
                .ToList();

            if (rows.Count == 0)
            {
                finished = true;

                break;
            }

            var itemIds = rows.Select(row => row.ItemId).ToArray();
            var items = await session.Query<QueueItem, QueueItemIndex>(
                    index => index.ItemId.IsIn(itemIds),
                    collection: ContactCenterStorage.CollectionName)
                .ListAsync(cancellationToken);

            var saved = 0;

            foreach (var item in items)
            {
                // Saving the item unchanged writes its index row again, now with the dialer profile it records. The
                // concurrency check means a change made by routing meanwhile is never overwritten; that change re-indexed
                // the item anyway.
                if (!string.IsNullOrEmpty(item.DialerProfileId))
                {
                    await session.SaveAsync(item, checkConcurrency: true, collection: ContactCenterStorage.CollectionName, cancellationToken: cancellationToken);
                    saved++;
                }
            }

            try
            {
                await session.SaveChangesAsync(cancellationToken);
            }
            catch (ConcurrencyException)
            {
                // Another node moved one of these items first and indexed it as it did; the page is read again next run.
                if (logger.IsEnabled(LogLevel.Debug))
                {
                    logger.LogDebug("A queue item changed while its dialer profile was being indexed; the page is indexed again on the next run.");
                }

                break;
            }

            reindexed += saved;
            cursor = rows.Max(row => row.DocumentId);
        }

        run.AddItems(reindexed, "indexed");

        if (reindexed > 0 && logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("Indexed the dialer profile of {QueueItemCount} queue items saved before the queue item index carried it.", reindexed);
        }

        await serviceProvider.UpdateBackfillStateAsync<ContactCenterBackfillState>(saved =>
        {
            if (finished)
            {
                saved.Completed.Add(BackfillName);
                saved.Cursors.Remove(BackfillName);
            }
            else
            {
                saved.Cursors[BackfillName] = new ContactCenterBackfillCursor { DocumentId = cursor };
            }
        });

        return finished;
    }
}
