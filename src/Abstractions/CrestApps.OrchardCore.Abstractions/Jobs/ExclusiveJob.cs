using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Locking;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Jobs;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Jobs;

/// <summary>
/// The base class of the scheduled jobs of CrestApps modules: work the site has to do once, whatever the number of
/// servers, and never twice at the same time.
/// </summary>
/// <remarks>
/// <para>
/// Orchard Core queues a single run for each occurrence of a schedule, on whichever server takes it first. A run
/// someone starts from the admin while the scheduled one executes would still execute next to it, which most of this
/// work can't stand: it charges cards, sends e-mails and closes periods. A run therefore holds a lock, and a run that
/// finds it taken does nothing, or queues itself again when it <see cref="TakesTurns"/>.
/// </para>
/// <para>
/// The work executes in a scope of its own that is committed before the lock is released, so the next run always reads
/// what this one saved. Resolve services from the provider that is passed, not in the constructor of the job.
/// </para>
/// <para>
/// A run that reports an error (<see cref="MeasuredTaskRun.ReportError"/>) fails once its work is saved, so the admin
/// shows the failure.
/// </para>
/// <para>
/// A run that fails is stored for weeks, and people who may only see jobs read it, so it says that it failed and never
/// why: the text of an exception can carry a connection string, an address or a customer's data. The application log
/// has the exception that left the job. One that is reported is logged by the job itself, which knows what to leave out.
/// </para>
/// <para>
/// Every run is measured as the background tasks are (<see cref="BackgroundTaskTelemetry"/>), and its log and result
/// under <b>Tools</b> > <b>Jobs</b> tell what became of the items it processed.
/// </para>
/// </remarks>
public abstract class ExclusiveJob : IJob
{
    // A run counts against the limit of its server from its start, also while it waits for a lock. So it waits just long
    // enough for a short job to end, and then leaves its place to others until it is due again.
    private static readonly TimeSpan _turnTimeout = TimeSpan.FromSeconds(5);
    private const int MinTurnDelaySeconds = 10;
    private const int MaxTurnDelaySeconds = 20;

    /// <summary>
    /// Gets how long the lock lives when its server stops without releasing it. A run that takes longer can be
    /// joined by another one. Jobs that take turns return the same one, long enough for the longest of them.
    /// </summary>
    public abstract TimeSpan LockExpiration { get; }

    /// <summary>
    /// Gets the name of the lock a run holds: the full name of the job, unless jobs that change the same records share
    /// one so they take turns (<see cref="TakesTurns"/>). Jobs that are due in the same minute start together, and would otherwise undo each other's
    /// changes.
    /// </summary>
    protected virtual string LockName => GetType().FullName;

    /// <summary>
    /// Gets a value indicating whether the job shares its lock with other jobs, so a run that finds it taken waits for its
    /// turn: it is queued again a few seconds later, until it gets the lock. A job with a lock of its own only finds it
    /// taken by another run of itself, which does the same work, so it does nothing.
    /// </summary>
    protected virtual bool TakesTurns => false;

    /// <summary>
    /// Gets a value indicating whether the duration of a run is measured against <see cref="LockExpiration"/>. Turn it
    /// off for a job that locks each item it processes, and may outlive its own lock.
    /// </summary>
    protected virtual bool MeasuresLockUtilization => true;

    /// <summary>
    /// Gets the run that executes, for a job whose runs have parameters. It is set before anything else of the job is
    /// read, so <see cref="LockName"/> can depend on them. A job is created for each run.
    /// </summary>
    protected JobExecutionContext Context { get; private set; }

    /// <inheritdoc/>
    public async Task ExecuteAsync(JobExecutionContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);

        Context = context;
        MeasuredTaskRun measured = null;

        try
        {
            await BackgroundTaskTelemetry.RunAsync(
                GetType().Name,
                run =>
                {
                    measured = run;

                    return ExecuteLockedAsync(context, run, cancellationToken);
                },
                MeasuresLockUtilization ? LockExpiration : null);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            context.ServiceProvider.GetService<ILoggerFactory>()?.CreateLogger(GetType())
                .LogError(exception, "The run '{RunId}' of the job '{JobName}' failed.", context.Run?.RunId, context.Run?.JobName);

            // Without the exception as its cause: Orchard Core stores the whole of what is thrown here on the run.
            throw new InvalidOperationException($"The run failed ({exception.GetType().Name}). The application log has the details.");
        }

        if (measured.Error is null && measured.Outcome != CrestAppsOrchardCoreTelemetry.OutcomeError)
        {
            return;
        }

        cancellationToken.ThrowIfCancellationRequested();

        // The work logged a failure and went on. What it did is saved and the lock is released by now, so failing the run
        // loses nothing. As a success it would hide the failure, and a job that keeps no succeeded runs would delete it.
        throw new InvalidOperationException("Some of the work failed. The application log has the details.");
    }

    /// <summary>
    /// Gets the key of the distributed lock with a name, for work outside a job that must not overlap one.
    /// </summary>
    /// <param name="lockName">The name of the lock.</param>
    /// <returns>The key.</returns>
    public static string GetLockKey(string lockName)
        => $"Job:{lockName}";

    /// <summary>
    /// Does the work of a run.
    /// </summary>
    /// <param name="serviceProvider">The services of the scope the work executes in.</param>
    /// <param name="run">Where the work reports the items it processed, that it had nothing to do, or a failure it logged.</param>
    /// <param name="cancellationToken">A token that is canceled when the run is canceled, or its server stops.</param>
    /// <returns>A task that completes when the work is done. An exception fails the run, and is logged.</returns>
    protected abstract Task ExecuteAsync(IServiceProvider serviceProvider, MeasuredTaskRun run, CancellationToken cancellationToken);

    private async Task ExecuteLockedAsync(JobExecutionContext context, MeasuredTaskRun run, CancellationToken cancellationToken)
    {
        var distributedLock = context.ServiceProvider.GetRequiredService<IDistributedLock>();
        var key = GetLockKey(LockName);
        var (locker, locked) = TakesTurns
            ? await distributedLock.TryAcquireLockAsync(key, _turnTimeout, LockExpiration)
            : await distributedLock.TryAcquireLockWithoutWaitingAsync(key, LockExpiration);

        if (!locked)
        {
            run.SkipForLease();

            if (TakesTurns)
            {
                await QueueNextTurnAsync(context);
            }
            else
            {
                context.LogWarning("Another run holds the lock of this job, so this one did nothing.");
            }

            return;
        }

        await using var acquiredLock = locker;

        if (ShellScope.Current is null)
        {
            await ExecuteAsync(context.ServiceProvider, run, cancellationToken);
        }
        else
        {
            await ShellScope.UsingChildScopeAsync(scope => ExecuteAsync(scope.ServiceProvider, run, cancellationToken));
        }

        foreach (var (result, count) in run.Items)
        {
            context.LogInformation($"{result}: {count}");
        }

        if (run.Items.Count > 0)
        {
            context.SetResult(run.Items);
        }

        if (run.Outcome == BackgroundTaskTelemetry.OutcomeBudgetExceeded)
        {
            context.LogWarning("The run reached its limit before the work was done. The next one goes on with it.");
        }
    }

    // It keeps the schedule and the deduplication key of the run, so the schedule doesn't queue another one meanwhile, and
    // waiting doesn't pile up. The key is set on the run itself: this run still has it, and would be returned instead.
    private static async Task QueueNextTurnAsync(JobExecutionContext context)
    {
        var current = context.Run;
        var dueUtc = context.ServiceProvider.GetRequiredService<IClock>().UtcNow
            .AddSeconds(Random.Shared.Next(MinTurnDelaySeconds, MaxTurnDelaySeconds));

        await context.ServiceProvider.GetRequiredService<IJobManager>().EnqueueAsync(current.JobName, current.Parameters, request =>
        {
            request.Title = current.Title;
            request.DueUtc = dueUtc;
            request.Trigger = current.Trigger;
            request.TriggeredBy = current.TriggeredBy;
            request.CorrelationId = current.CorrelationId;
            request.ScheduleId = current.ScheduleId;
            request.MaxAttempts = current.MaxAttempts;
            request.Alter = next =>
            {
                next.DeduplicationKey = current.DeduplicationKey;
                next.RunAsUserId = current.RunAsUserId;
            };
        });

        context.LogInformation("Another job that changes the same records is running. This one was queued again, and starts once it is done.");
    }
}
