using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.DncRegistry.Indexes;
using CrestApps.OrchardCore.DncRegistry.Models;
using CrestApps.OrchardCore.DncRegistry.Services;
using CrestApps.OrchardCore.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Jobs;
using OrchardCore.Localization;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.DncRegistry.Jobs;

public sealed class LocalDncImportJob : ExclusiveJob
{
    /// <summary>
    /// The unique name of the job, which its runs and schedules refer to.
    /// </summary>
    public const string Name = "LocalDncImport";

    /// <inheritdoc/>
    public override TimeSpan LockExpiration => TimeSpan.FromSeconds(30);

    private static readonly TimeSpan _importLockTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _importLockExpiration = TimeSpan.FromMinutes(30);

    /// <summary>
    /// Describes the job: its title and what it does, as the admin shows them, and when it runs by default.
    /// </summary>
    /// <param name="job">The descriptor of the job.</param>
    public static void Describe(JobDescriptor job)
    {
        job.Title = LocalizationSource.Create<LocalDncImportJob>("Local DNC import processor");
        job.Description = LocalizationSource.Create<LocalDncImportJob>("Regularly checks for pending Local DNC imports, and for imports and deletions that stalled or failed, and starts a run for each one.");
        job.Schedule = "*/10 * * * *";
        job.KeepSucceededRuns = false;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Each list gets a run of its own, on any server. Orchard Core queues no run of a schedule while the one before it
    /// executes, so a large list in this run would hold up every other one until it is done.
    /// </remarks>
    protected override async Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var jobManager = serviceProvider.GetRequiredService<IJobManager>();
        var utcNow = serviceProvider.GetRequiredService<IClock>().UtcNow;
        var lists = await serviceProvider.GetRequiredService<ISession>().Query<LocalDncList, LocalDncListIndex>(x =>
                x.Status == LocalDncListStatus.Pending
                || x.Status == LocalDncListStatus.Processing
                || x.Status == LocalDncListStatus.Failed
                || x.Status == LocalDncListStatus.Deleting,
                collection: DncRegistryConstants.CollectionName)
            .OrderBy(x => x.CreatedUtc)
            .ListAsync(cancellationToken);

        // Deletions go first: they free the space an import might be failing for.
        var work = lists
            .Select(list => (List: list, Action: LocalDncListRecoveryPolicy.Evaluate(list, utcNow)))
            .Where(item => item.Action != LocalDncListRecoveryAction.None)
            .OrderBy(item => item.Action == LocalDncListRecoveryAction.Delete ? 0 : 1)
            .Select(item => item.List)
            .ToList();

        if (work.Count == 0)
        {
            run.Skip();

            return;
        }

        foreach (var list in work)
        {
            // One that already has a run that waits or executes doesn't get another.
            await jobManager.EnqueueAsync<LocalDncListJob>(new LocalDncListJobParameters { ListId = list.ListId }, request =>
            {
                request.Title = list.Name;
                request.DeduplicationKey = list.ListId;
            });
        }

        run.AddItems(work.Count, "queued");
    }

    /// <summary>
    /// Imports a list someone asked for, whatever stopped it before.
    /// </summary>
    internal static Task ProcessEntriesAsync(IServiceProvider serviceProvider, string listId, CancellationToken cancellationToken = default)
        => ProcessListAsync(serviceProvider, listId, recover: false, run: null, cancellationToken);

    /// <summary>
    /// Does what is due for a list: its import, or an import or a deletion that stopped.
    /// </summary>
    internal static Task RecoverAsync(IServiceProvider serviceProvider, string listId, MeasuredTaskRun run = null, CancellationToken cancellationToken = default)
        => ProcessListAsync(serviceProvider, listId, recover: true, run, cancellationToken);

    private static async Task ProcessListAsync(
        IServiceProvider serviceProvider,
        string listId,
        bool recover,
        MeasuredTaskRun run,
        CancellationToken cancellationToken)
    {
        var session = serviceProvider.GetRequiredService<ISession>();
        var distributedLock = serviceProvider.GetRequiredService<IDistributedLock>();
        var utcNow = serviceProvider.GetRequiredService<IClock>().UtcNow;
        var logger = serviceProvider.GetRequiredService<ILogger<LocalDncImportJob>>();

        var lists = await session.Query<LocalDncList, LocalDncListIndex>(x => x.ListId == listId && x.Status != LocalDncListStatus.Completed, collection: DncRegistryConstants.CollectionName)
            .ListAsync(cancellationToken);

        var work = lists
            .Where(list => recover || list.Status != LocalDncListStatus.Deleting)
            .Select(list => (List: list, Action: recover ? LocalDncListRecoveryPolicy.Evaluate(list, utcNow) : LocalDncListRecoveryAction.Import))
            .Where(item => item.Action != LocalDncListRecoveryAction.None)
            .ToList();

        if (work.Count == 0)
        {
            run?.Skip();

            return;
        }

        var imports = 0;
        var deletions = 0;
        var failed = 0;
        var contended = 0;

        foreach (var (list, action) in work)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                break;
            }

            try
            {
                if (action == LocalDncListRecoveryAction.Delete)
                {
                    await ResumeDeletionAsync(serviceProvider, list, logger, cancellationToken);
                    deletions++;

                    continue;
                }

                if (await ImportAsync(serviceProvider, distributedLock, list, logger, cancellationToken))
                {
                    imports++;
                }
                else
                {
                    contended++;
                }
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                failed++;
                run?.ReportError(ex);

                // One list must not keep the others waiting; it is picked up again on the next run.
                logger.LogError(
                    ex,
                    "The local DNC import job could not {Action} list '{ListId}' ({Status}). It will be retried on the next run.",
                    action == LocalDncListRecoveryAction.Delete ? "delete" : "import",
                    list.ListId,
                    list.Status);
            }
        }

        run?.AddItems(imports, "imported");
        run?.AddItems(deletions, "deleted");
        run?.AddItems(failed, "failed");
        run?.AddItems(contended, "skipped_lock");
    }

    internal static string GetImportLockKey(string listId)
        => "local-dnc-import:" + listId;

    private static async Task ResumeDeletionAsync(
        IServiceProvider serviceProvider,
        LocalDncList list,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (logger.IsEnabled(LogLevel.Warning))
        {
            logger.LogWarning(
                "Resuming the deletion of local DNC list '{ListId}' ('{Name}'), which has been deleting without progress since {ProcessSaveUtc:o}. Last error: {Error}",
                list.ListId,
                list.Name,
                list.ProcessSaveUtc,
                list.Error ?? "(none)");
        }

        // DeleteAsync takes the list lock itself, so it must not be held here.
        await using var scope = serviceProvider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<ILocalDncListManager>();
        await manager.DeleteAsync(list.ListId, cancellationToken);
    }

    /// <summary>
    /// Imports a list under its lock.
    /// </summary>
    /// <returns><see langword="false"/> when another worker holds the lock of the list.</returns>
    private static async Task<bool> ImportAsync(
        IServiceProvider serviceProvider,
        IDistributedLock distributedLock,
        LocalDncList list,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        (var locker, var locked) = await distributedLock.TryAcquireLockAsync(
            GetImportLockKey(list.ListId),
            _importLockTimeout,
            _importLockExpiration);

        if (!locked)
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                logger.LogDebug(
                    "Skipped local DNC list '{ListId}' ({Status}) because another worker holds its lock.",
                    list.ListId,
                    list.Status);
            }

            return false;
        }

        await using var acquiredLock = locker;

        if (list.Status == LocalDncListStatus.Processing && logger.IsEnabled(LogLevel.Warning))
        {
            logger.LogWarning(
                "Resuming the import of local DNC list '{ListId}' ('{Name}') at row {TotalProcessed} of {TotalRecords}; it has saved no progress since {ProcessSaveUtc:o}.",
                list.ListId,
                list.Name,
                list.TotalProcessed,
                list.TotalRecords,
                list.ProcessSaveUtc);
        }
        else if (list.Status == LocalDncListStatus.Failed && logger.IsEnabled(LogLevel.Warning))
        {
            logger.LogWarning(
                "Retrying the failed import of local DNC list '{ListId}' ('{Name}') at row {TotalProcessed} of {TotalRecords} (automatic attempt {Attempt} of {MaxAttempts}). Last error: {Error}",
                list.ListId,
                list.Name,
                list.TotalProcessed,
                list.TotalRecords,
                list.FailedAttempts + 1,
                LocalDncListRecoveryPolicy.MaxAutomaticImportAttempts,
                list.Error);
        }

        if (list.Status == LocalDncListStatus.Failed)
        {
            // The attempt about to be made: the first automatic retry of a list that failed once is attempt 2.
            RetryTelemetry.RecordRetry("dnc", "failed_import", list.FailedAttempts + 1);
        }

        await using var scope = serviceProvider.CreateAsyncScope();
        var manager = scope.ServiceProvider.GetRequiredService<ILocalDncListManager>();
        await manager.ProcessImportAsync(list.ListId, cancellationToken);

        return true;
    }
}
