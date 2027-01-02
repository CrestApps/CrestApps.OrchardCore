using System.Globalization;
using CrestApps.Core;
using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;
using CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Plans;
using CrestApps.OrchardCore.Learning.Moodle.Core.Records;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Does the work of a run in the background: stage after stage, a batch at a time. Each batch has a scope of its own,
/// which saves the records, their outcomes and how far the run is together, so a run that is stopped anywhere goes on
/// where it was. Nobody is told of anything it does.
/// </summary>
public sealed class MoodleRunHandler : ILeasedWorkHandler<MoodleRun>
{
    private const int MaxAttempts = 3;

    private readonly IServiceScopeFactory _scopes;
    private readonly ILeasedWorkQueue<MoodleRun> _queue;
    private readonly MoodleStages _stages;
    private readonly IMoodleSourceStore _sources;
    private readonly MoodleSourceWorkspaces _workspaces;
    private readonly MoodleRunTurns _turns;
    private readonly ShellSettings _shellSettings;
    private readonly IClock _clock;
    private readonly MoodleMoveOptions _options;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MoodleRunHandler"/> class.
    /// </summary>
    /// <param name="scopes">Makes the scopes of the batches outside a shell scope.</param>
    /// <param name="queue">The queue, which keeps a run with this server while a batch takes long.</param>
    /// <param name="stages">What carries or compares each kind of record.</param>
    /// <param name="sources">The sources.</param>
    /// <param name="workspaces">The extracted backups.</param>
    /// <param name="turns">The turns the sites of this server take.</param>
    /// <param name="shellSettings">The settings of this site.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="options">The options.</param>
    /// <param name="logger">The logger.</param>
    public MoodleRunHandler(
        IServiceScopeFactory scopes,
        ILeasedWorkQueue<MoodleRun> queue,
        MoodleStages stages,
        IMoodleSourceStore sources,
        MoodleSourceWorkspaces workspaces,
        MoodleRunTurns turns,
        ShellSettings shellSettings,
        IClock clock,
        IOptions<MoodleMoveOptions> options,
        ILogger<MoodleRunHandler> logger)
    {
        _scopes = scopes;
        _queue = queue;
        _stages = stages;
        _sources = sources;
        _workspaces = workspaces;
        _turns = turns;
        _shellSettings = shellSettings;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    private enum Step
    {
        GoOn,
        Halt,
        TimeIsUp,
    }

    /// <inheritdoc/>
    public async Task<LeasedWorkOutcome> HandleAsync(MoodleRun work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        using var turn = _turns.TryTake(_shellSettings.TenantId ?? _shellSettings.Name, _options.RunsPerServer, _clock.UtcNow);

        if (turn is null)
        {
            return LeasedWorkOutcome.Wait("Other sites on this server are moving now.");
        }

        using var quiet = QuietWork.Begin();

        try
        {
            return await WorkAsync(work, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException && work.AttemptCount + 1 >= MaxAttempts)
        {
            // It fails again and again without getting anywhere, so a person has to look.
            await StopAsync(work, new ImportReason(MoodleReasons.Error, Log(exception, work.ItemId)));

            return LeasedWorkOutcome.Done;
        }
    }

    private async Task<LeasedWorkOutcome> WorkAsync(MoodleRun work, CancellationToken cancellationToken)
    {
        if (!await BeginAsync(work))
        {
            return LeasedWorkOutcome.Done;
        }

        var source = await _sources.FindByIdAsync(work.SourceId, cancellationToken);
        var opened = source is null ? null : await _workspaces.OpenAsync(source, _options.TimeSlice, cancellationToken);

        if (opened?.Error == MoodleSourceErrors.Preparing)
        {
            return LeasedWorkOutcome.Wait("The package is still being extracted.");
        }

        if (opened?.Source is null)
        {
            await StopAsync(work, new ImportReason(MoodleReasons.SourceUnreadable, opened?.Error ?? MoodleSourceErrors.NotFound));

            return LeasedWorkOutcome.Done;
        }

        await using var records = opened.Source;
        var until = _clock.UtcNow + _options.TimeSlice;

        foreach (var stage in work.Stages.Where(stage => stage.Status is MoodleRunStageStatus.Waiting or MoodleRunStageStatus.Running))
        {
            switch (await RunStageAsync(work, stage, records, until, cancellationToken))
            {
                case Step.Halt:
                    return LeasedWorkOutcome.Done;

                case Step.TimeIsUp:
                    return LeasedWorkOutcome.Wait("The run goes on in its next turn.");
            }
        }

        await CountNeedsAsync(work, records, cancellationToken);
        await InScopeAsync(async services =>
        {
            if (await FindOpenRunAsync(services, work.ItemId) is { } run)
            {
                await services.GetRequiredService<IImportRunStore>().EndAsync(run, ImportRunStatus.Completed, CancellationToken.None);
            }
        });

        return LeasedWorkOutcome.Done;
    }

    private async Task<Step> RunStageAsync(MoodleRun work, MoodleRunStage stage, IMoodleRecordSource source, DateTime until, CancellationToken cancellationToken)
    {
        if (_stages.Find(work.IsComparison, stage.Kind) is not { } carrier)
        {
            // The feature that carries it was turned off since the run began.
            return await ChangeStageAsync(work, stage, saved => saved.Status = MoodleRunStageStatus.NotInSource);
        }

        // Reading needs no ledger: what the records became is asked for when a batch is planned.
        var reading = new MoodleCarryContext(new ImportRun { ItemId = work.ItemId }, source, work.Answers, ledger: null);

        if (stage.Total is null)
        {
            var total = await carrier.ReadAsync(reading, cancellationToken).LongCountAsync(cancellationToken);
            var begun = await ChangeStageAsync(work, stage, saved =>
            {
                saved.Status = MoodleRunStageStatus.Running;
                saved.Total = total;
            });

            if (begun == Step.Halt)
            {
                return begun;
            }
        }

        var size = carrier.BatchSize > 0 ? carrier.BatchSize : _options.BatchSize;

        await foreach (var batch in carrier.ReadAsync(reading, cancellationToken).Skip((int)stage.Position).Chunk(size).WithCancellation(cancellationToken))
        {
            if (_clock.UtcNow >= until)
            {
                return Step.TimeIsUp;
            }

            if (await CarryAsync(work, stage, source, batch, cancellationToken) == Step.Halt)
            {
                return Step.Halt;
            }
        }

        return await ChangeStageAsync(work, stage, saved => saved.Status = MoodleRunStageStatus.Completed);
    }

    // A batch that fails is done again one record at a time, so one broken record costs only itself.
    private async Task<Step> CarryAsync(MoodleRun work, MoodleRunStage stage, IMoodleRecordSource source, MoodleRecord[] batch, CancellationToken cancellationToken)
    {
        try
        {
            return await CarryBatchAsync(work, stage, source, batch, cancellationToken);
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or ConcurrencyException))
        {
            if (batch.Length == 1)
            {
                var failed = new MoodleCarryPlan(batch[0]).Fail(MoodleReasons.Error, Log(exception, work.ItemId));

                return await WriteAsync(work, stage, [failed]);
            }

            _logger.LogWarning(exception, "A batch of {Count} records of the kind '{Kind}' failed in the move '{RunId}'. It is done again one record at a time.", batch.Length, stage.Kind, work.ItemId);
        }

        foreach (var record in batch)
        {
            if (await CarryAsync(work, stage, source, [record], cancellationToken) == Step.Halt)
            {
                return Step.Halt;
            }
        }

        return Step.GoOn;
    }

    private async Task<Step> CarryBatchAsync(MoodleRun work, MoodleRunStage stage, IMoodleRecordSource source, MoodleRecord[] batch, CancellationToken cancellationToken)
    {
        MoodleRun saved = null;
        IReadOnlyList<MoodleCarryPlan> planned = null;

        await InScopeAsync(async services =>
        {
            if (await FindOpenRunAsync(services, work.ItemId) is not { } run)
            {
                return;
            }

            var carrier = services.GetRequiredService<MoodleStages>().Find(work.IsComparison, stage.Kind);
            var context = new MoodleCarryContext(run, source, work.Answers, services.GetRequiredService<IImportLedger>()) { SourceId = work.SourceId, IsComparison = work.IsComparison };
            var plans = await carrier.PlanAsync(context, batch, cancellationToken);

            if (plans.Count != batch.Length)
            {
                throw new InvalidOperationException($"The carrier of '{stage.Kind}' planned {plans.Count} of {batch.Length} records.");
            }

            if (work.IsComparison)
            {
                await services.GetRequiredService<IMoodleComparisonService>().AcceptKnownAsync(run, stage.Kind, plans, cancellationToken);
            }

            if (run.IsDryRun || carrier is not IMoodleRecordCarrier writer)
            {
                // Whatever the planning wrote by mistake is thrown away. The outcomes are saved in a scope of their own.
                planned = plans;
                await services.GetRequiredService<ISession>().CancelAsync();

                return;
            }

            await using (new LeasedWorkRenewal<MoodleRun>(_queue, _clock, _logger, work, _options.Lease))
            {
                await writer.CarryAsync(context, plans, cancellationToken);
            }

            saved = await WriteAsync(services, work, stage, run, plans);
        });

        return planned is null
            ? Take(work, stage, saved)
            : await WriteAsync(work, stage, planned);
    }

    private async Task<Step> WriteAsync(MoodleRun work, MoodleRunStage stage, IReadOnlyList<MoodleCarryPlan> plans)
    {
        MoodleRun saved = null;

        await InScopeAsync(async services =>
        {
            if (await FindOpenRunAsync(services, work.ItemId) is { } run)
            {
                saved = await WriteAsync(services, work, stage, run, plans);
            }
        });

        return Take(work, stage, saved);
    }

    // Writes the outcomes and how far the run is in the session of the scope.
    private async Task<MoodleRun> WriteAsync(IServiceProvider services, MoodleRun work, MoodleRunStage stage, ImportRun run, IReadOnlyList<MoodleCarryPlan> plans)
    {
        await services.GetRequiredService<IImportLedger>().RecordAsync(
            run,
            [.. plans.SelectMany(plan => plan.Parts.Select(part => part.Plan.ToResult(run, part.Kind)).Prepend(plan.ToResult(run, stage.Kind)))],
            CancellationToken.None);

        var saved = await ChangeStageAsync(services, work, stage, changed =>
        {
            changed.Position += plans.Count;
            changed.Failed += plans.Count(plan => plan.Outcome == ImportOutcome.Failed);
        });

        if (saved is not null && FailsTooOften(saved, out var failed, out var looked))
        {
            run.Status = ImportRunStatus.Stopped;
            run.StatusReason = new ImportReason(
                MoodleReasons.TooManyFailures,
                failed.ToString(CultureInfo.InvariantCulture),
                looked.ToString(CultureInfo.InvariantCulture));
            await services.GetRequiredService<IImportRunStore>().UpdateAsync(run, CancellationToken.None);
        }

        return saved;
    }

    private bool FailsTooOften(MoodleRun work, out long failed, out long looked)
    {
        failed = work.Stages.Sum(stage => stage.Failed) - work.AcceptedFailures;
        looked = work.Stages.Sum(stage => stage.Position);

        return failed >= _options.MinimumFailures && failed > looked * _options.MaximumFailureRate;
    }

    private async Task<Step> ChangeStageAsync(MoodleRun work, MoodleRunStage stage, Action<MoodleRunStage> change)
    {
        MoodleRun saved = null;
        await InScopeAsync(async services => saved = await ChangeStageAsync(services, work, stage, change));

        return Take(work, stage, saved);
    }

    // The stored work is changed only while this server still has it, and its lease begins anew with every batch.
    private async Task<MoodleRun> ChangeStageAsync(IServiceProvider services, MoodleRun work, MoodleRunStage stage, Action<MoodleRunStage> change)
    {
        var store = services.GetRequiredService<IMoodleRunStore>();
        var stored = await store.FindAsync(work.ItemId, CancellationToken.None);

        if (stored is not { Status: LeasedWorkItemStatus.Claimed }
            || stored.OwnerToken != work.OwnerToken
            || stored.FenceToken != work.FenceToken
            || stored.FindStage(stage.Kind) is not { } saved
            || saved.Position != stage.Position)
        {
            // Another server has the run now. What this scope did is not saved.
            await services.GetRequiredService<ISession>().CancelAsync();

            return null;
        }

        change(saved);
        stored.AttemptCount = 0;
        stored.NextAttemptUtc = _clock.UtcNow + _options.Lease;
        await store.SaveAsync(stored, CancellationToken.None);

        return stored;
    }

    // A dry run also says whether the plan of this site has room. Without that, its report is still worth having.
    private async Task CountNeedsAsync(MoodleRun work, IMoodleRecordSource source, CancellationToken cancellationToken)
    {
        if (work.IsComparison)
        {
            return;
        }

        try
        {
            await InScopeAsync(async services =>
            {
                if (services.GetService<IMoodlePlanCheck>() is not { } check || await FindOpenRunAsync(services, work.ItemId) is not { IsDryRun: true } run)
                {
                    return;
                }

                var context = new MoodleCarryContext(run, source, work.Answers, services.GetRequiredService<IImportLedger>()) { SourceId = work.SourceId };
                var needs = await check.CountAsync(context, cancellationToken);
                var store = services.GetRequiredService<IMoodleRunStore>();

                if (await store.FindAsync(work.ItemId, CancellationToken.None) is { } stored && stored.OwnerToken == work.OwnerToken && stored.FenceToken == work.FenceToken)
                {
                    stored.Needs = [.. needs];
                    await store.SaveAsync(stored, CancellationToken.None);
                }
            });
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogError(exception, "What the move '{RunId}' needs of the plan of this site could not be counted.", work.ItemId);
        }
    }

    // Brings this server's copy up to date once the scope was saved.
    private static Step Take(MoodleRun work, MoodleRunStage stage, MoodleRun saved)
    {
        if (saved?.FindStage(stage.Kind) is not { } changed)
        {
            return Step.Halt;
        }

        stage.Status = changed.Status;
        stage.Position = changed.Position;
        stage.Total = changed.Total;
        stage.Failed = changed.Failed;
        work.AttemptCount = 0;

        return Step.GoOn;
    }

    private static async Task<ImportRun> FindOpenRunAsync(IServiceProvider services, string runId)
        => await services.GetRequiredService<IImportRunStore>().FindByIdAsync(runId, CancellationToken.None) is { Status: ImportRunStatus.Running } run
            ? run
            : null;

    private async Task<bool> BeginAsync(MoodleRun work)
    {
        var begun = false;

        await InScopeAsync(async services =>
        {
            var runs = services.GetRequiredService<IImportRunStore>();
            var run = await runs.FindByIdAsync(work.ItemId, CancellationToken.None);

            begun = run?.Status is ImportRunStatus.Waiting or ImportRunStatus.Running;

            if (run?.Status == ImportRunStatus.Waiting)
            {
                run.Status = ImportRunStatus.Running;
                run.StartedUtc ??= _clock.UtcNow;
                await runs.UpdateAsync(run, CancellationToken.None);
            }
        });

        return begun;
    }

    private Task StopAsync(MoodleRun work, ImportReason reason)
        => InScopeAsync(async services =>
        {
            if (await FindOpenRunAsync(services, work.ItemId) is { } run)
            {
                run.Status = ImportRunStatus.Stopped;
                run.StatusReason = reason;
                await services.GetRequiredService<IImportRunStore>().UpdateAsync(run, CancellationToken.None);
            }
        });

    private string Log(Exception exception, string runId)
    {
        var id = UniqueId.GenerateId()[^8..];
        _logger.LogError(exception, "The move '{RunId}' had the error '{ErrorId}'.", runId, id);

        return id;
    }

    private async Task InScopeAsync(Func<IServiceProvider, Task> action)
    {
        if (ShellScope.Current is not null)
        {
            await ShellScope.UsingChildScopeAsync(scope => SaveAsync(scope.ServiceProvider, action));

            return;
        }

        await using var scope = _scopes.CreateAsyncScope();
        await SaveAsync(scope.ServiceProvider, action);
    }

    // Saved here rather than when the scope ends, so a batch whose writes fail counts as failed.
    private static async Task SaveAsync(IServiceProvider services, Func<IServiceProvider, Task> action)
    {
        await action(services);
        await services.GetRequiredService<ISession>().SaveChangesAsync(CancellationToken.None);
    }
}
