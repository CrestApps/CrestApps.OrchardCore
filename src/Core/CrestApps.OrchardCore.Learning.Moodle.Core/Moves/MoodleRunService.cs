using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.WorkQueues;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Starts runs and changes where they stand.
/// </summary>
public sealed class MoodleRunService : IMoodleRunService
{
    internal const string LockName = "MOODLE_MOVE";

    private const int PageSize = 50;

    private static readonly TimeSpan _lockTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan _lockExpiration = TimeSpan.FromMinutes(5);

    private readonly IMoodleSourceStore _sources;
    private readonly IImportRunStore _runs;
    private readonly IMoodleRunStore _work;
    private readonly ILeasedWorkQueue<MoodleRun> _queue;
    private readonly IMoodleMappingService _mappings;
    private readonly MoodleSourceWorkspaces _workspaces;
    private readonly MoodleStages _stages;
    private readonly IDistributedLock _locks;
    private readonly ISession _session;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleRunService"/> class.
    /// </summary>
    /// <param name="sources">The sources.</param>
    /// <param name="runs">The runs in the ledger.</param>
    /// <param name="work">The work of the runs.</param>
    /// <param name="queue">The queue the background work takes the runs from.</param>
    /// <param name="mappings">The answers.</param>
    /// <param name="workspaces">The extracted backups.</param>
    /// <param name="stages">What carries or compares each kind of record.</param>
    /// <param name="locks">Keeps two starts apart.</param>
    /// <param name="session">The YesSql session.</param>
    /// <param name="clock">The clock.</param>
    public MoodleRunService(
        IMoodleSourceStore sources,
        IImportRunStore runs,
        IMoodleRunStore work,
        ILeasedWorkQueue<MoodleRun> queue,
        IMoodleMappingService mappings,
        MoodleSourceWorkspaces workspaces,
        MoodleStages stages,
        IDistributedLock locks,
        ISession session,
        IClock clock)
    {
        _sources = sources;
        _runs = runs;
        _work = work;
        _queue = queue;
        _mappings = mappings;
        _workspaces = workspaces;
        _stages = stages;
        _locks = locks;
        _session = session;
        _clock = clock;
    }

    /// <inheritdoc/>
    public Task<MoodleRunResult> StartAsync(string sourceId, bool isDryRun, string userId, CancellationToken cancellationToken = default)
        => StartAsync(
            sourceId,
            async (source, records) =>
            {
                var answers = await _mappings.ResolveAsync(records, cancellationToken);

                if (!isDryRun && answers.Unanswered.Count > 0)
                {
                    return Refuse(MoodleRunErrors.Unanswered, answers.Unanswered.Count.ToString(CultureInfo.InvariantCulture));
                }

                return await EnqueueAsync(
                    source,
                    records,
                    new MoodleRun { MappingVersion = answers.Version, Answers = answers.Answers },
                    isDryRun,
                    userId,
                    cancellationToken);
            },
            cancellationToken);

    /// <inheritdoc/>
    public Task<MoodleRunResult> StartComparisonAsync(string sourceId, string userId, CancellationToken cancellationToken = default)
        => StartAsync(
            sourceId,
            async (source, records) =>
            {
                if (await FindLastMoveAsync(source.GetSourceSystem(), cancellationToken) is not { } moved ||
                    await _work.FindAsync(moved.ItemId, cancellationToken) is not { } work)
                {
                    return Refuse(MoodleRunErrors.NothingMoved);
                }

                // Against other backups it would call everything that is newer a difference.
                if (work.SourceId != source.ItemId || source.ModifiedUtc > moved.CreatedUtc)
                {
                    return Refuse(MoodleRunErrors.SourceChanged);
                }

                // It reads the records as the run that brought them did, whatever was answered since.
                return await EnqueueAsync(
                    source,
                    records,
                    new MoodleRun { IsComparison = true, MappingVersion = work.MappingVersion, Answers = work.Answers },
                    isDryRun: true,
                    userId,
                    cancellationToken);
            },
            cancellationToken);

    /// <inheritdoc/>
    public async Task<ImportRun> FindLastMoveAsync(string sourceSystem, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(sourceSystem);

        for (var skip = 0; ; skip += PageSize)
        {
            var (_, runs) = await _runs.PageByImporterAsync(MoodleConstants.Importer, skip, PageSize, cancellationToken);

            if (runs.FirstOrDefault(run => run is { IsDryRun: false, Status: ImportRunStatus.Completed } && run.SourceSystem == sourceSystem) is { } found)
            {
                return found;
            }

            if (runs.Count < PageSize)
            {
                return null;
            }
        }
    }

    /// <inheritdoc/>
    public async Task<ImportRun> FindOpenAsync(CancellationToken cancellationToken = default)
        => await _runs.GetOpenAsync(MoodleConstants.Importer, cancellationToken) is [var run, ..] ? run
            : await _runs.GetOpenAsync(MoodleConstants.ComparisonImporter, cancellationToken) is [var comparison, ..] ? comparison
            : null;

    /// <inheritdoc/>
    public Task<MoodleRunResult> PauseAsync(string runId, CancellationToken cancellationToken = default)
        => ChangeAsync(
            runId,
            async run =>
            {
                if (run.Status is not (ImportRunStatus.Waiting or ImportRunStatus.Running))
                {
                    return false;
                }

                run.Status = ImportRunStatus.Paused;
                await _runs.UpdateAsync(run, cancellationToken);

                return true;
            },
            cancellationToken);

    /// <inheritdoc/>
    public async Task<MoodleRunResult> ResumeAsync(string runId, CancellationToken cancellationToken = default)
    {
        var result = await ChangeAsync(
            runId,
            async run =>
            {
                if (run.Status is not (ImportRunStatus.Paused or ImportRunStatus.Stopped))
                {
                    return false;
                }

                await ReopenAsync(run, cancellationToken);

                return true;
            },
            cancellationToken);

        if (result.Succeeded)
        {
            await WakeAsync(runId, work => work.AcceptedFailures = work.Stages.Sum(stage => stage.Failed), cancellationToken);
        }

        return result;
    }

    /// <inheritdoc/>
    public Task<MoodleRunResult> CancelAsync(string runId, CancellationToken cancellationToken = default)
        => ChangeAsync(
            runId,
            async run =>
            {
                if (run.Status.IsEnded())
                {
                    return false;
                }

                await _runs.EndAsync(run, ImportRunStatus.Canceled, cancellationToken);

                return true;
            },
            cancellationToken);

    /// <inheritdoc/>
    public async Task<MoodleRunResult> RepeatStageAsync(string runId, string kind, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(kind);

        var result = await ChangeAsync(
            runId,
            async run =>
            {
                var work = await _work.FindAsync(runId, cancellationToken);
                var stage = work is { IsComparison: false } ? work.FindStage(kind) : null;

                if (stage is null or { Status: MoodleRunStageStatus.NotInSource }
                    || run.Status is ImportRunStatus.Waiting or ImportRunStatus.Running or ImportRunStatus.Canceled)
                {
                    return false;
                }

                // A run that ended can only go on while no other one is open, and not after a later one: that one's
                // newer records would be overwritten.
                if (run.Status.IsEnded() && !await IsNewestAsync(run, cancellationToken))
                {
                    return false;
                }

                await ReopenAsync(run, cancellationToken);

                return true;
            },
            cancellationToken);

        if (result.Succeeded)
        {
            await WakeAsync(
                runId,
                work =>
                {
                    var stage = work.FindStage(kind);
                    stage.Status = MoodleRunStageStatus.Waiting;
                    stage.Position = 0;
                    stage.Total = null;
                    stage.Failed = 0;
                    work.AcceptedFailures = work.Stages.Sum(other => other.Failed);
                },
                cancellationToken);
        }

        return result;
    }

    private static bool IsOurs(ImportRun run)
        => run?.Importer is MoodleConstants.Importer or MoodleConstants.ComparisonImporter;

    private static MoodleRunResult Refuse(string error, string detail = null)
        => new() { Error = error, ErrorDetail = detail };

    private Task<MoodleRunResult> StartAsync(string sourceId, Func<MoodleSource, IMoodleRecordSource, Task<MoodleRunResult>> start, CancellationToken cancellationToken)
        => LockedAsync(async () =>
        {
            if (await _sources.FindByIdAsync(sourceId, cancellationToken) is not { } source)
            {
                return Refuse(MoodleRunErrors.NotFound);
            }

            if (source.Files.Count == 0)
            {
                return Refuse(MoodleRunErrors.EmptySource);
            }

            if (await FindOpenAsync(cancellationToken) is not null)
            {
                return Refuse(MoodleRunErrors.AnotherRun);
            }

            var opened = await _workspaces.OpenAsync(source, cancellationToken);

            if (opened.Source is null)
            {
                return Refuse(MoodleRunErrors.UnreadableSource, opened.Error);
            }

            await using var records = opened.Source;

            return await start(source, records);
        });

    private async Task<MoodleRunResult> EnqueueAsync(MoodleSource source, IMoodleRecordSource records, MoodleRun work, bool isDryRun, string userId, CancellationToken cancellationToken)
    {
        var run = new ImportRun
        {
            ItemId = UniqueId.GenerateId(),
            Importer = work.IsComparison ? MoodleConstants.ComparisonImporter : MoodleConstants.Importer,
            SourceSystem = source.GetSourceSystem(),
            Title = source.Title,
            IsDryRun = isDryRun,
            Status = ImportRunStatus.Waiting,
            UserId = userId,
            CreatedUtc = _clock.UtcNow,
            Groups = records.Courses.ToDictionary(course => course.Id, course => course.FullName, StringComparer.Ordinal),
        };

        work.ItemId = run.ItemId;
        work.SourceId = source.ItemId;
        work.Stages =
        [
            .. _stages.List(work.IsComparison).Select(stage => new MoodleRunStage
            {
                Kind = stage.Kind,
                Status = stage.CanRead(records) ? MoodleRunStageStatus.Waiting : MoodleRunStageStatus.NotInSource,
            }),
        ];

        await _runs.CreateAsync(run, cancellationToken);
        await _queue.EnqueueAsync(work, cancellationToken);
        await _session.SaveChangesAsync(cancellationToken);

        return new MoodleRunResult { Run = run };
    }

    private async Task<bool> IsNewestAsync(ImportRun run, CancellationToken cancellationToken)
        => (await _runs.PageByImporterAsync(run.Importer, 0, 1, cancellationToken)).Items[0].ItemId == run.ItemId && await FindOpenAsync(cancellationToken) is null;

    private async Task ReopenAsync(ImportRun run, CancellationToken cancellationToken)
    {
        run.Status = ImportRunStatus.Waiting;
        run.StatusReason = null;
        run.EndedUtc = null;
        run.Totals = [];

        await _runs.UpdateAsync(run, cancellationToken);
    }

    // The queue saves in a session of its own, so the run is saved first: the background work finds both changes.
    private Task<MoodleRun> WakeAsync(string runId, Action<MoodleRun> change, CancellationToken cancellationToken)
        => _queue.UpdateAsync(
            runId,
            work =>
            {
                change(work);
                work.Status = LeasedWorkItemStatus.Pending;
                work.OwnerToken = null;
                work.AttemptCount = 0;
                work.LastError = null;
                work.NextAttemptUtc = _clock.UtcNow;

                return true;
            },
            cancellationToken);

    private Task<MoodleRunResult> ChangeAsync(string runId, Func<ImportRun, Task<bool>> change, CancellationToken cancellationToken)
        => LockedAsync(async () =>
        {
            ArgumentException.ThrowIfNullOrEmpty(runId);

            if (await _runs.FindByIdAsync(runId, cancellationToken) is not { } run || !IsOurs(run))
            {
                return Refuse(MoodleRunErrors.NotFound);
            }

            if (!await change(run))
            {
                return new MoodleRunResult { Error = MoodleRunErrors.NotPossible, Run = run };
            }

            await _session.SaveChangesAsync(cancellationToken);

            return new MoodleRunResult { Run = run };
        });

    private async Task<MoodleRunResult> LockedAsync(Func<Task<MoodleRunResult>> action)
    {
        var (locker, locked) = await _locks.TryAcquireLockAsync(LockName, _lockTimeout, _lockExpiration);

        if (!locked)
        {
            return Refuse(MoodleRunErrors.AnotherRun);
        }

        await using (locker)
        {
            return await action();
        }
    }
}
