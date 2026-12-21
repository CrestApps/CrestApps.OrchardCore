using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Sends the due step of a claimed follow-up, once, in a unit of work of its own.
/// </summary>
/// <remarks>
/// What the kind's handler keeps is committed first, and then the step's outcome is recorded on the follow-up as it is
/// stored by then, whoever changed it in the meantime: a follow-up that was paused or canceled while its step went out
/// stays paused or canceled, with the step marked sent, so resuming it never sends the step again. Only a site that
/// stops (or loses its database) between the sending and the record leaves the step scheduled, and then it is sent
/// again.
/// </remarks>
public sealed class FollowUpStepRunner
{
    private readonly ISession _session;
    private readonly ILeasedWorkQueue<FollowUp> _queue;
    private readonly IFollowUpKindCatalog _kinds;
    private readonly FollowUpSendWindowService _sendWindows;
    private readonly FollowUpAnnouncer _announcer;
    private readonly IEnumerable<IFollowUpObserver> _observers;
    private readonly IServiceProvider _serviceProvider;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpStepRunner"/> class.
    /// </summary>
    /// <param name="session">The session of the step's unit of work.</param>
    /// <param name="queue">The follow-up queue, which the step's outcome is recorded through.</param>
    /// <param name="kinds">The registered kinds and their settings.</param>
    /// <param name="sendWindows">The time zone and send window rules.</param>
    /// <param name="announcer">Tells the observers what was recorded.</param>
    /// <param name="observers">The observers, which send the steps of a kind without a handler.</param>
    /// <param name="serviceProvider">The services of the step's unit of work, which the kind's handler is taken from.</param>
    /// <param name="clock">The clock.</param>
    public FollowUpStepRunner(
        ISession session,
        ILeasedWorkQueue<FollowUp> queue,
        IFollowUpKindCatalog kinds,
        FollowUpSendWindowService sendWindows,
        FollowUpAnnouncer announcer,
        IEnumerable<IFollowUpObserver> observers,
        IServiceProvider serviceProvider,
        IClock clock)
    {
        _session = session;
        _queue = queue;
        _kinds = kinds;
        _sendWindows = sendWindows;
        _announcer = announcer;
        _observers = observers;
        _serviceProvider = serviceProvider;
        _clock = clock;
    }

    internal async Task<FollowUpStepRun> RunAsync(FollowUp claimed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(claimed);

        var followUp = await LoadAsync(claimed.ItemId, cancellationToken);
        var now = _clock.UtcNow;

        // The claim still has to be this worker's: a person may have paused or canceled the follow-up since, or its lease
        // ran out while the worker was busy with the ones before it, so that another worker may claim it at any moment.
        if (followUp is null || !IsHeld(followUp, claimed) || followUp.NextAttemptUtc <= now)
        {
            return FollowUpStepRun.Lost();
        }

        if (followUp.State != FollowUpState.Active || followUp.GetNextStep() is not { } step)
        {
            return FollowUpStepRun.Done();
        }

        if (step.DueUtc > now)
        {
            return FollowUpStepRun.Wait(step.DueUtc);
        }

        if (_kinds.Find(followUp.Kind) is not { } kind)
        {
            // The module that registers the kind is off; the follow-up waits for it without using up attempts.
            return FollowUpStepRun.Retry($"No module registers the follow-up kind '{followUp.Kind}'.", countsAttempt: false);
        }

        var settings = await _kinds.GetSettingsAsync(kind.Name, cancellationToken);

        if (settings is not { Enabled: true })
        {
            // Nothing goes out, so a follow-up someone paused or canceled just now is left as they made it.
            return await RecordAsync(claimed, step.Number, FollowUpStepResult.Skipped("The follow-up kind is turned off."), onlyWhileHeld: true, announceStep: true);
        }

        var timeZoneId = await _sendWindows.GetTimeZoneIdAsync();
        var opensUtc = await _sendWindows.NextOpenUtcAsync(now, settings.SendWindow, timeZoneId, cancellationToken);

        if (opensUtc > now)
        {
            return FollowUpStepRun.Wait(opensUtc);
        }

        var result = await SendAsync(followUp, step, kind, cancellationToken);

        if (result.Outcome == FollowUpStepOutcome.Retry)
        {
            return FollowUpStepRun.Retry(result.Note ?? "The step could not be sent.");
        }

        // The step went out. From here on nothing is canceled: a site that shuts down still records it.
        await _session.SaveChangesAsync(CancellationToken.None);

        return await RecordAsync(claimed, step.Number, result, onlyWhileHeld: false, announceStep: kind.HandlerType is not null);
    }

    // The follow-up is read, not tracked: a handler or a workflow that changes it through IFollowUpService gets a copy of
    // its own from the session, and saves that.
    private async Task<FollowUp> LoadAsync(string itemId, CancellationToken cancellationToken)
    {
        var followUp = await _session.Query<FollowUp, FollowUpIndex>(index => index.ItemId == itemId, collection: FollowUpsConstants.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        if (followUp is not null)
        {
            _session.Detach(followUp, FollowUpsConstants.CollectionName);
        }

        return followUp;
    }

    private async Task<FollowUpStepResult> SendAsync(FollowUp followUp, FollowUpStep step, FollowUpKind kind, CancellationToken cancellationToken)
    {
        if (kind.HandlerType is null)
        {
            // The steps of a kind without a handler are sent by the observers, such as a workflow that starts with the
            // Follow-up Due event, so a failure here is a step that was not sent.
            step.Status = FollowUpStepStatus.Sent;
            step.CompletedUtc = _clock.UtcNow;

            foreach (var observer in _observers)
            {
                await observer.OnChangedAsync(new FollowUpChange
                {
                    Kind = FollowUpChangeKind.StepDue,
                    FollowUp = followUp,
                    Step = step,
                }, cancellationToken);
            }

            return FollowUpStepResult.Sent();
        }

        if (_serviceProvider.GetService(kind.HandlerType) is not IFollowUpKindHandler handler)
        {
            return FollowUpStepResult.Retry($"The handler of the follow-up kind '{kind.Name}' is not registered.");
        }

        return await handler.SendAsync(new FollowUpStepContext
        {
            FollowUp = followUp,
            Step = step,
            Kind = kind,
        }, cancellationToken) ?? FollowUpStepResult.Sent();
    }

    private async Task<FollowUpStepRun> RecordAsync(FollowUp claimed, int stepNumber, FollowUpStepResult result, bool onlyWhileHeld, bool announceStep)
    {
        var now = _clock.UtcNow;
        var wasOpen = false;

        var stored = await _queue.UpdateAsync(claimed.ItemId, item =>
        {
            wasOpen = item.IsOpen;

            return (!onlyWhileHeld || IsHeld(item, claimed)) && FollowUpTransitions.RecordStep(item, stepNumber, result, now);
        }, CancellationToken.None);

        if (stored is null)
        {
            return FollowUpStepRun.Lost();
        }

        var step = stored.Steps.First(step => step.Number == stepNumber);

        if (announceStep && step.Status is FollowUpStepStatus.Sent or FollowUpStepStatus.Skipped)
        {
            await _announcer.AnnounceAsync(step.Status == FollowUpStepStatus.Sent ? FollowUpChangeKind.StepDue : FollowUpChangeKind.StepSkipped, stored, step);
        }

        if (wasOpen && !stored.IsOpen)
        {
            await _announcer.AnnounceAsync(stored.State == FollowUpState.Completed ? FollowUpChangeKind.Completed : FollowUpChangeKind.Canceled, stored);
        }

        if (!IsHeld(stored, claimed))
        {
            // Paused or canceled while the step went out: it is off the queue already, so there is no claim to settle.
            return FollowUpStepRun.Lost();
        }

        return stored.State == FollowUpState.Active && stored.GetNextStep() is { } next
            ? FollowUpStepRun.Wait(next.DueUtc)
            : FollowUpStepRun.Done();
    }

    private static bool IsHeld(FollowUp followUp, FollowUp claimed)
        => !string.IsNullOrEmpty(claimed.OwnerToken) &&
            string.Equals(followUp.OwnerToken, claimed.OwnerToken, StringComparison.Ordinal) &&
            followUp.FenceToken == claimed.FenceToken;
}
