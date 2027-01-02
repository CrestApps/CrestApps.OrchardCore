using CrestApps.OrchardCore.ContentTransfer.Ledger;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Lets one change at a time be made to what the move reads, and none while a run reads it.
/// </summary>
public sealed class MoodleSourceGuard
{
    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);

    private readonly IMoodleSourceStore _sources;
    private readonly IImportRunStore _runs;
    private readonly IMoodleRunStore _work;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleSourceGuard"/> class.
    /// </summary>
    /// <param name="sources">The sources.</param>
    /// <param name="runs">The runs of the import ledger.</param>
    /// <param name="work">The work of the runs.</param>
    /// <param name="locks">The locks of the site.</param>
    /// <param name="session">The database session.</param>
    /// <param name="clock">The clock.</param>
    public MoodleSourceGuard(
        IMoodleSourceStore sources,
        IImportRunStore runs,
        IMoodleRunStore work,
        IDistributedLock locks,
        ISession session,
        IClock clock)
    {
        _sources = sources;
        _runs = runs;
        _work = work;
        _locks = locks;
        _session = session;
        _clock = clock;
    }

    /// <summary>
    /// Changes a source.
    /// </summary>
    /// <param name="sourceId">The id of the source.</param>
    /// <param name="change">The change, which saves with <see cref="SaveAsync"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>What the change gave, or why it could not be made.</returns>
    public async Task<MoodleSourceResult> ChangeAsync(string sourceId, Func<MoodleSource, Task<MoodleSourceResult>> change, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourceId);
        ArgumentNullException.ThrowIfNull(change);

        // Starting a run takes the same lock, so a run never begins while its source changes.
        var (locker, locked) = await _locks.TryAcquireLockAsync(MoodleRunService.LockName, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return new MoodleSourceResult { Error = MoodleSourceErrors.InUse };
        }

        await using (locker)
        {
            // What the session read before it had the lock may have been changed since. Saving lets go of it.
            await _session.SaveChangesAsync(cancellationToken);

            if (await _sources.FindByIdAsync(sourceId, cancellationToken) is not { } source)
            {
                return new MoodleSourceResult { Error = MoodleSourceErrors.NotFound };
            }

            return await IsInUseAsync(sourceId, cancellationToken)
                ? new MoodleSourceResult { Error = MoodleSourceErrors.InUse }
                : await change(source);
        }
    }

    /// <summary>
    /// Saves a source that was changed.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task that completes when it is saved.</returns>
    public async Task SaveAsync(MoodleSource source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);

        source.ModifiedUtc = _clock.UtcNow;

        if (source.Files.Count == 0 && source.Packages.Count == 0 && source.FilesDeletedUtc is null)
        {
            // The next backup or package says which site it is, which may be another one.
            source.SiteKey = null;
            source.WwwRoot = null;
            source.Release = null;
        }

        await _sources.UpdateAsync(source, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);
    }

    private async Task<bool> IsInUseAsync(string sourceId, CancellationToken cancellationToken)
    {
        foreach (var run in (await _runs.GetOpenAsync(MoodleConstants.Importer, cancellationToken)).Concat(await _runs.GetOpenAsync(MoodleConstants.ComparisonImporter, cancellationToken)))
        {
            if ((await _work.FindAsync(run.ItemId, cancellationToken))?.SourceId == sourceId)
            {
                return true;
            }
        }

        return false;
    }
}
