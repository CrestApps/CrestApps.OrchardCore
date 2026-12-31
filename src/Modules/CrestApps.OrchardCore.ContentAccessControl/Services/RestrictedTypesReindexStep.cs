using System.Diagnostics;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Data.Documents;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.ContentAccessControl.Services;

/// <summary>
/// Indexes the roles of a content type's items again after its restriction changed. The request that changes the type does it
/// right after the change is saved (<see cref="IndexNowAsync"/>) and keeps how far it got in this step, which is asked for in
/// the transaction that saves the type. When the request doesn't finish, because the site stopped or an item failed, the
/// background task goes on from there. Without it the rest of the items stayed hidden from the people allowed to see them
/// (#1800).
/// </summary>
/// <remarks>
/// The step's data holds a <see cref="RestrictedTypeChange"/> for each change of a type, under a key of its own. Only one of
/// the requests and the background task indexes the items of a type at a time. A type that changes again while its items are
/// being indexed starts again from the first item, and the background task indexes them once more when both are done, because
/// another node may have read the type as it was before.
/// </remarks>
internal sealed class RestrictedTypesReindexStep : IResumableStep
{
    /// <summary>
    /// The step's name.
    /// </summary>
    public const string StepName = "ContentAccessControl.RestrictedTypes";

    private const char KeySeparator = '|';
    private const int BatchesPerPass = 5;

    // The tries of a pass whose progress can't be saved, because another node saved the steps at that moment.
    private const int MaxConflicts = 5;

    // How long after its last sign a request is taken for stopped. By then every node also reads the type as it is now.
    private static readonly TimeSpan _takeOverAfter = TimeSpan.FromMinutes(2);

    // A request waits for a run of the step that is indexing the type; the step leaves a type in use for its next run.
    private static readonly TimeSpan _requestLockTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan _stepLockTimeout = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);

    private readonly RestrictedItemsIndexer _indexer;
    private readonly IDistributedLock _distributedLock;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="RestrictedTypesReindexStep"/> class.
    /// </summary>
    /// <param name="indexer">Indexes the items.</param>
    /// <param name="distributedLock">Keeps two of them from indexing one type at a time.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public RestrictedTypesReindexStep(
        RestrictedItemsIndexer indexer,
        IDistributedLock distributedLock,
        IClock clock,
        ILogger<RestrictedTypesReindexStep> logger)
    {
        _indexer = indexer;
        _distributedLock = distributedLock;
        _clock = clock;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Name => StepName;

    /// <summary>
    /// Gets how long a run goes on. The tenant's other background tasks wait for it, so it is short, and a type with many items
    /// takes several runs.
    /// </summary>
    internal TimeSpan MaxDuration { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Returns a new key for a change of a content type's restriction.
    /// </summary>
    /// <param name="contentType">The content type.</param>
    public static string CreateKey(string contentType)
    {
        ArgumentException.ThrowIfNullOrEmpty(contentType);

        return contentType + KeySeparator + Guid.NewGuid().ToString("N");
    }

    /// <summary>
    /// Asks for the step after a content type's restriction changed, or keeps how far the indexing got since.
    /// </summary>
    /// <param name="steps">The tenant's resumable steps.</param>
    /// <param name="key">The key of the change.</param>
    /// <param name="change">How far the indexing is.</param>
    public static Task RequestAsync(ResumableSteps steps, string key, RestrictedTypeChange change)
    {
        ArgumentNullException.ThrowIfNull(steps);
        ArgumentException.ThrowIfNullOrEmpty(key);

        return steps.RequestAsync(StepName, new Dictionary<string, string> { [key] = change.ToString() });
    }

    /// <summary>
    /// Indexes the items of a content type now, a few batches at a time. Each pass commits what it asks the search indexes to
    /// do together with where it got to. It leaves the rest to the background task when an item fails, or when something else
    /// keeps indexing the type.
    /// </summary>
    /// <param name="contentType">The content type.</param>
    /// <param name="key">The key of the change the step was asked for with.</param>
    public static async Task IndexNowAsync(string contentType, string key)
    {
        var distributedLock = ShellScope.Services.GetRequiredService<IDistributedLock>();
        var change = new RestrictedTypeChange();
        var conflicts = 0;

        while (!change.IsDone && change.Progress.FailedRuns == 0)
        {
            var (locker, locked) = await TryLockAsync(distributedLock, contentType, _requestLockTimeout);

            if (!locked)
            {
                return;
            }

            // Held until the pass is committed, which happens when its scope ends. That scope doesn't activate the tenant: a
            // migration that restricts a type runs while the tenant is being activated, which waits for this task to end.
            await using var held = locker;
            var next = change;

            try
            {
                await ShellScope.UsingChildScopeAsync(activateShell: false, execute: async scope =>
                {
                    var services = scope.ServiceProvider;
                    var steps = services.GetRequiredService<ResumableSteps>();

                    // A deferred task also runs after a request that failed, whose change wasn't saved, and the step neither.
                    if (!await steps.IsPendingAsync(StepName))
                    {
                        next = new RestrictedTypeChange(default, IsDone: true);

                        return;
                    }

                    var (progress, done) = await services.GetRequiredService<RestrictedItemsIndexer>().IndexBatchesAsync([contentType], include: null, change.Progress, BatchesPerPass);

                    next = new RestrictedTypeChange(progress, services.GetRequiredService<IClock>().UtcNow, done);

                    await RequestAsync(steps, key, next);
                });
            }
            catch (DocumentStoreCommitException) when (++conflicts < MaxConflicts)
            {
                // Nothing of the pass was committed but the items themselves, so it is done again.
                continue;
            }

            conflicts = 0;
            change = next;
        }
    }

    /// <inheritdoc/>
    public async Task<bool> RunAsync(ResumableStepContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var started = Stopwatch.GetTimestamp();

        // The cursor holds the type the last run had no time to finish. This one starts with the types after it, so a type with
        // many items doesn't keep the others waiting.
        var contentTypes = context.Data.Keys
            .Select(GetContentType)
            .Distinct(StringComparer.Ordinal)
            .OrderBy(contentType => string.CompareOrdinal(contentType, context.Cursor) <= 0)
            .ThenBy(contentType => contentType, StringComparer.Ordinal)
            .ToList();

        foreach (var contentType in contentTypes)
        {
            // Locked before its changes become one. A request that indexes the type writes only how far its own change is.
            var (locker, locked) = await TryLockAsync(_distributedLock, contentType, _stepLockTimeout);

            if (!locked)
            {
                continue;
            }

            await using var held = locker;

            if (FindChange(context, contentType) is not { } key)
            {
                continue;
            }

            try
            {
                while (await IndexAsync(context, key, contentType))
                {
                    if (Stopwatch.GetElapsedTime(started) >= MaxDuration)
                    {
                        context.Cursor = contentType;

                        return false;
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // The other types keep their progress, which failing the step would lose.
                _logger.LogError(exception, "Content Access Control could not index the roles of the items of the content type '{ContentType}'; it goes on from the same item on the next run.", contentType);
            }
        }

        return context.Data.Count == 0;
    }

    // Returns the key of the change to go on with, or null when there is nothing to do for the type now. Several changes become
    // one that starts from the first item.
    private string FindChange(ResumableStepContext context, string contentType)
    {
        var changes = context.Data
            .Where(entry => GetContentType(entry.Key) == contentType)
            .Select(entry => (entry.Key, Change: RestrictedTypeChange.Parse(entry.Value)))
            .ToList();

        if (changes.Any(change => IsInHand(change.Change)))
        {
            return null;
        }

        var (key, only) = changes[0];

        if (changes.Count > 1)
        {
            foreach (var other in changes.Skip(1))
            {
                context.Data.Remove(other.Key);
            }

            context.Data[key] = new RestrictedTypeChange().ToString();
        }
        else if (only.IsDone)
        {
            context.Data.Remove(key);

            return null;
        }

        return key;
    }

    // Indexes a few batches of a type and keeps where it got to; returns whether this run goes on with the type. A batch that
    // failed waits for the next run, as the cause may have passed by then.
    private async Task<bool> IndexAsync(ResumableStepContext context, string key, string contentType)
    {
        var (progress, done) = await _indexer.IndexBatchesAsync([contentType], include: null, RestrictedTypeChange.Parse(context.Data[key]).Progress, BatchesPerPass);

        if (done)
        {
            context.Data.Remove(key);
        }
        else
        {
            context.Data[key] = new RestrictedTypeChange(progress).ToString();
        }

        return !done && progress.FailedRuns == 0;
    }

    private static Task<(ILocker Locker, bool Locked)> TryLockAsync(IDistributedLock distributedLock, string contentType, TimeSpan timeout)
        => distributedLock.TryAcquireLockAsync(StepName + KeySeparator + contentType, timeout, _lockExpiration);

    private bool IsInHand(RestrictedTypeChange change)
        => change.InHandUtc is { } inHandUtc && (_clock.UtcNow - inHandUtc).Duration() < _takeOverAfter;

    private static string GetContentType(string key)
        => key[..key.LastIndexOf(KeySeparator)];
}
