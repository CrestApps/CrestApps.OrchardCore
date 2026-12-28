using CrestApps.Core.Models;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Environment.Shell.Scope;
using YesSql;

namespace CrestApps.OrchardCore.YesSql.Core.WorkQueues;

/// <summary>
/// Drains a leased work queue: it claims each item, hands it to the queue's <see cref="ILeasedWorkHandler{T}"/> in a scope
/// of its own, saves that scope, and settles the claim. Use it for work that must follow a saved change, such as telling
/// the observers of a record: enqueue the work in the same unit of work as the change, commit, then call
/// <see cref="RunAsync"/>. A background task that calls <see cref="RunDueAsync"/> does what failed or never ran.
/// </summary>
/// <typeparam name="T">The work item type.</typeparam>
public sealed class LeasedWorkRunner<T>
    where T : CatalogItem, ILeasedWorkItem
{
    private const int MaxErrorLength = 1_000;

    private readonly ILeasedWorkQueue<T> _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly LeasedWorkRunnerOptions<T> _options;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LeasedWorkRunner{T}"/> class.
    /// </summary>
    /// <param name="queue">The queue.</param>
    /// <param name="scopeFactory">Makes the scopes outside a shell scope.</param>
    /// <param name="options">How the queue is drained.</param>
    /// <param name="logger">The logger.</param>
    public LeasedWorkRunner(
        ILeasedWorkQueue<T> queue,
        IServiceScopeFactory scopeFactory,
        IOptions<LeasedWorkRunnerOptions<T>> options,
        ILogger<LeasedWorkRunner<T>> logger)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    /// <summary>
    /// Does the work just saved, now. Never throws for work that fails: it stays in the queue for the background task.
    /// </summary>
    /// <param name="workIds">The ids of the items, saved already.</param>
    /// <returns>A task that ends when every item was tried once.</returns>
    public async Task RunAsync(IEnumerable<string> workIds)
    {
        ArgumentNullException.ThrowIfNull(workIds);

        foreach (var workId in workIds)
        {
            try
            {
                if (await _queue.TryClaimAsync(workId, _options.Lease, CancellationToken.None) is { } work)
                {
                    await SettleAsync(work);
                }
            }
            catch (Exception exception)
            {
                // The item is still in the queue, so the background task does it.
                _logger.LogError(exception, "The {WorkType} '{WorkId}' could not be run; it is tried again later.", typeof(T).Name, workId);
            }
        }
    }

    /// <summary>
    /// Does the work that is due, up to the most one run takes. Each item is claimed only when its turn comes, so its lease
    /// never runs out while others are done before it.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests. Work already claimed is finished.</param>
    /// <returns>How many items were done and how many were not.</returns>
    public async Task<(int Done, int Failed)> RunDueAsync(CancellationToken cancellationToken = default)
    {
        var done = 0;
        var failed = 0;

        while (done + failed < _options.MaxPerRun && !cancellationToken.IsCancellationRequested)
        {
            var claimed = await _queue.ClaimDueAsync(1, _options.Lease, cancellationToken);

            if (claimed.Count == 0)
            {
                // Nothing is due, or another server took it first and goes on with the rest.
                break;
            }

            if (await SettleAsync(claimed[0]))
            {
                done++;
            }
            else
            {
                failed++;
            }
        }

        return (done, failed);
    }

    private async Task<bool> SettleAsync(T work)
    {
        LeasedWorkOutcome outcome = default;
        var tellHandler = false;

        try
        {
            await InScopeAsync(async services =>
            {
                var handler = services.GetRequiredService<ILeasedWorkHandler<T>>();

                tellHandler = handler is ILeasedWorkSettledHandler<T>;
                outcome = await handler.HandleAsync(work, CancellationToken.None);

                // Saved here rather than when the scope ends, so work whose writes fail counts as failed.
                await services.GetRequiredService<ISession>().SaveChangesAsync(CancellationToken.None);
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "The {WorkType} '{WorkId}' failed on attempt {Attempt}.", typeof(T).Name, work.ItemId, work.AttemptCount + 1);

            if (await _queue.RetryAsync(work, Fit(exception.Message), _options.Backoff, cancellationToken: CancellationToken.None) == LeasedWorkItemStatus.DeadLettered)
            {
                _logger.LogError("The {WorkType} '{WorkId}' failed too often and is no longer tried.", typeof(T).Name, work.ItemId);

                await TellSettledAsync(work, tellHandler, LeasedWorkItemStatus.DeadLettered, Fit(exception.Message));
            }

            return false;
        }

        switch (outcome.Kind)
        {
            case LeasedWorkOutcomeKind.Wait:
                await _queue.RetryAsync(work, Fit(outcome.Reason), _ => _options.WaitDelay, countAttempt: false, cancellationToken: CancellationToken.None);

                return false;

            case LeasedWorkOutcomeKind.GiveUp:
                _logger.LogError("The {WorkType} '{WorkId}' was given up: {Reason}", typeof(T).Name, work.ItemId, outcome.Reason);

                if (await _queue.AbandonAsync(work, Fit(outcome.Reason), cancellationToken: CancellationToken.None))
                {
                    await TellSettledAsync(work, tellHandler, LeasedWorkItemStatus.DeadLettered, Fit(outcome.Reason));
                }

                return false;

            default:
                if (await _queue.CompleteAsync(work, cancellationToken: CancellationToken.None))
                {
                    await TellSettledAsync(work, tellHandler, LeasedWorkItemStatus.Completed, error: null);
                }

                return true;
        }
    }

    private async Task TellSettledAsync(T work, bool tellHandler, LeasedWorkItemStatus status, string error)
    {
        if (!tellHandler)
        {
            return;
        }

        // The claimed copy is told as it was settled; the stored item was changed in a session of the queue's own.
        work.Status = status;
        work.LastError = error;

        try
        {
            await InScopeAsync(async services =>
            {
                if (services.GetRequiredService<ILeasedWorkHandler<T>>() is ILeasedWorkSettledHandler<T> handler)
                {
                    await handler.SettledAsync(work, CancellationToken.None);
                    await services.GetRequiredService<ISession>().SaveChangesAsync(CancellationToken.None);
                }
            });
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "What follows the settled {WorkType} '{WorkId}' failed.", typeof(T).Name, work.ItemId);
        }
    }

    private async Task InScopeAsync(Func<IServiceProvider, Task> operation)
    {
        if (ShellScope.Current is not null)
        {
            await ShellScope.UsingChildScopeAsync(scope => operation(scope.ServiceProvider));

            return;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        await operation(scope.ServiceProvider);
    }

    private static string Fit(string error)
        => error?.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
}
