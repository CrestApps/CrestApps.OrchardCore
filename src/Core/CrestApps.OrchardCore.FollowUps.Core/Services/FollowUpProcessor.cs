using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Drains the follow-up queue: claims the follow-ups whose next step is due, runs each in a unit of work of its own
/// (<see cref="FollowUpStepRunner"/>), and settles the claim: due again at the next step, retried with a back-off, or
/// completed. A step whose every try fails is given up on, and the follow-up goes on with the next one.
/// </summary>
public sealed class FollowUpProcessor
{
    private const int MaxPerRun = 500;

    private static readonly TimeSpan _lease = TimeSpan.FromMinutes(5);
    private static readonly Func<int, TimeSpan> _backoff = LeasedWorkBackoff.Exponential(TimeSpan.FromMinutes(5), TimeSpan.FromHours(6));
    private static readonly Func<int, TimeSpan> _waitForKind = _ => TimeSpan.FromHours(1);

    private readonly ILeasedWorkQueue<FollowUp> _queue;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly FollowUpRequestedChanges _changes;
    private readonly FollowUpAnnouncer _announcer;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpProcessor"/> class.
    /// </summary>
    /// <param name="queue">The follow-up queue.</param>
    /// <param name="scopeFactory">Creates the unit of work of each follow-up.</param>
    /// <param name="changes">The changes asked for, which are applied before anything is sent.</param>
    /// <param name="announcer">Tells the observers about a step that is given up on.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FollowUpProcessor(
        ILeasedWorkQueue<FollowUp> queue,
        IServiceScopeFactory scopeFactory,
        FollowUpRequestedChanges changes,
        FollowUpAnnouncer announcer,
        IClock clock,
        ILogger<FollowUpProcessor> logger,
        IStringLocalizer<FollowUpProcessor> stringLocalizer)
    {
        _queue = queue;
        _scopeFactory = scopeFactory;
        _changes = changes;
        _announcer = announcer;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
    }

    /// <summary>
    /// Runs every follow-up whose next step is due, oldest first. They are claimed one at a time, so that each step has
    /// the whole lease to go out in.
    /// </summary>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many follow-ups were run.</returns>
    public async Task<int> RunDueAsync(CancellationToken cancellationToken = default)
    {
        var count = 0;

        // Mostly nothing: a change is applied as soon as the request that asked for it ends, unless the site stopped then.
        await _changes.ApplyAsync(cancellationToken: cancellationToken);

        while (count < MaxPerRun && !cancellationToken.IsCancellationRequested)
        {
            var claimed = await _queue.ClaimDueAsync(1, _lease, cancellationToken);

            if (claimed.Count == 0)
            {
                break;
            }

            await RunAsync(claimed[0], cancellationToken);
            count++;
        }

        if (count > 0)
        {
            // What the handlers asked for while they sent.
            await _changes.ApplyAsync(cancellationToken: cancellationToken);
        }

        return count;
    }

    /// <summary>
    /// Runs one claimed follow-up and settles its claim.
    /// </summary>
    /// <param name="claimed">The follow-up as it was claimed.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public async Task RunAsync(FollowUp claimed, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(claimed);

        FollowUpStepRun run;

        try
        {
            // A unit of work of its own: what one follow-up keeps, or fails to keep, never reaches the next.
            await using var scope = _scopeFactory.CreateAsyncScope();

            run = await scope.ServiceProvider.GetRequiredService<FollowUpStepRunner>().RunAsync(claimed, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // A canceled task nobody asked for is a timeout inside the handler, a failure like any other.
            _logger.LogWarning(exception, "A step of the follow-up {FollowUpId} ({Kind}) failed and is tried again.", claimed.ItemId, claimed.Kind);
            run = FollowUpStepRun.Retry(S["The step failed. The site's log says why."]);
        }

        await SettleAsync(claimed, run, cancellationToken);
    }

    private async Task SettleAsync(FollowUp claimed, FollowUpStepRun run, CancellationToken cancellationToken)
    {
        switch (run.Kind)
        {
            case FollowUpStepRunKind.Wait:
                var nextUtc = run.NextUtc.GetValueOrDefault();

                await _queue.CompleteAsync(claimed, item =>
                {
                    item.Status = LeasedWorkItemStatus.Pending;
                    item.NextAttemptUtc = DateTime.SpecifyKind(nextUtc, DateTimeKind.Utc);

                    // Waiting for the send window uses up no try and forgets none: the tries start over with the next
                    // step (FollowUpTransitions), or a step that keeps failing would never be given up on. Completing
                    // the claim cleared the error.
                    item.LastError = item.AttemptCount > 0 ? claimed.LastError : null;
                }, cancellationToken);

                break;

            case FollowUpStepRunKind.Retry:
                await RetryAsync(claimed, run, cancellationToken);

                break;

            case FollowUpStepRunKind.Done:
                await _queue.CompleteAsync(claimed, cancellationToken: cancellationToken);

                break;
        }
    }

    private async Task RetryAsync(FollowUp claimed, FollowUpStepRun run, CancellationToken cancellationToken)
    {
        FollowUp stored = null;
        FollowUpStep failed = null;

        var status = await _queue.RetryAsync(claimed, run.Message, run.CountsAttempt ? _backoff : _waitForKind, run.CountsAttempt, item =>
        {
            stored = item;

            if (item.Status == LeasedWorkItemStatus.DeadLettered)
            {
                failed = FollowUpTransitions.GiveUpStep(item, run.Message, _clock.UtcNow);
                PutBack(item);
            }
        }, cancellationToken);

        if (status is null || failed is null)
        {
            return;
        }

        _logger.LogError("Step {Step} of the follow-up {FollowUpId} ({Kind}) could not be sent and is given up on.", failed.Number, claimed.ItemId, claimed.Kind);

        await _announcer.AnnounceAsync(FollowUpChangeKind.StepFailed, stored, failed);

        if (stored.State == FollowUpState.Completed)
        {
            await _announcer.AnnounceAsync(FollowUpChangeKind.Completed, stored);
        }
    }

    // A follow-up whose step was given up on isn't given up on itself: it waits for its next step, with all its tries.
    private static void PutBack(FollowUp followUp)
    {
        if (followUp.GetNextStep() is { } next)
        {
            followUp.Status = LeasedWorkItemStatus.Pending;
            followUp.NextAttemptUtc = next.DueUtc;
        }
        else
        {
            followUp.Status = LeasedWorkItemStatus.Completed;
        }
    }
}
