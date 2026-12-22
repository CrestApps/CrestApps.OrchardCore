using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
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
    // A closed window is looked at again within a day, so that corrected settings or business hours take effect.
    private static readonly TimeSpan _longestWait = TimeSpan.FromDays(1);

    private readonly ISession _session;
    private readonly ILeasedWorkQueue<FollowUp> _queue;
    private readonly IFollowUpKindCatalog _kinds;
    private readonly FollowUpSendWindowService _sendWindows;
    private readonly FollowUpRequestedChanges _changes;
    private readonly FollowUpRecords _records;
    private readonly FollowUpAnnouncer _announcer;
    private readonly IEnumerable<IFollowUpObserver> _observers;
    private readonly IServiceProvider _serviceProvider;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpStepRunner"/> class.
    /// </summary>
    /// <param name="session">The session of the step's unit of work.</param>
    /// <param name="queue">The follow-up queue, which the step's outcome is recorded through.</param>
    /// <param name="kinds">The registered kinds and their settings.</param>
    /// <param name="sendWindows">The time zone and send window rules.</param>
    /// <param name="changes">The changes asked for, which are applied before the step is sent.</param>
    /// <param name="records">Tells whether the follow-up's record was deleted.</param>
    /// <param name="announcer">Tells the observers what was recorded.</param>
    /// <param name="observers">The observers, which send the steps of a kind without a handler.</param>
    /// <param name="serviceProvider">The services of the step's unit of work, which the kind's handler is taken from.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public FollowUpStepRunner(
        ISession session,
        ILeasedWorkQueue<FollowUp> queue,
        IFollowUpKindCatalog kinds,
        FollowUpSendWindowService sendWindows,
        FollowUpRequestedChanges changes,
        FollowUpRecords records,
        FollowUpAnnouncer announcer,
        IEnumerable<IFollowUpObserver> observers,
        IServiceProvider serviceProvider,
        IClock clock,
        ILogger<FollowUpStepRunner> logger,
        IStringLocalizer<FollowUpStepRunner> stringLocalizer)
    {
        _session = session;
        _queue = queue;
        _kinds = kinds;
        _sendWindows = sendWindows;
        _changes = changes;
        _records = records;
        _announcer = announcer;
        _observers = observers;
        _serviceProvider = serviceProvider;
        _clock = clock;
        _logger = logger;
        S = stringLocalizer;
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

        // A pause or cancellation that is saved holds before the step goes out, even when nobody got to apply it yet.
        if (await _changes.ApplyAsync(followUp.ItemId, cancellationToken) > 0)
        {
            followUp = await LoadAsync(claimed.ItemId, cancellationToken);

            if (followUp is null || !IsHeld(followUp, claimed))
            {
                return FollowUpStepRun.Lost();
            }
        }

        if (followUp.State != FollowUpState.Active || followUp.GetNextStep() is not { } step)
        {
            return FollowUpStepRun.Done();
        }

        if (step.DueUtc > now)
        {
            return FollowUpStepRun.Wait(step.DueUtc);
        }

        if (await IsReplacedAsync(followUp, cancellationToken))
        {
            return await CancelClaimedAsync(claimed, S["Replaced by a newer follow-up."]);
        }

        if (await _records.IsDeletedAsync(followUp.Subject, cancellationToken))
        {
            return await CancelClaimedAsync(claimed, S["The record was deleted."]);
        }

        if (_kinds.Find(followUp.Kind) is not { } kind)
        {
            // The module that registers the kind is off; the follow-up waits for it without using up attempts.
            return FollowUpStepRun.Retry(S["No feature that is turned on sends this kind of follow-up."], countsAttempt: false);
        }

        var settings = await _kinds.GetSettingsAsync(kind.Name, cancellationToken);

        if (settings is not { Enabled: true })
        {
            // Nothing goes out, so a follow-up someone paused or canceled just now is left as they made it.
            return await RecordAsync(claimed, step.Number, FollowUpStepResult.Skipped(S["The follow-up kind is turned off."]), onlyWhileHeld: true, announceStep: true);
        }

        var timeZoneId = await _sendWindows.GetTimeZoneIdAsync();
        var opensUtc = await _sendWindows.NextOpenUtcAsync(now, settings.SendWindow, timeZoneId, cancellationToken);

        if (opensUtc is null || opensUtc > now)
        {
            var lookAgainUtc = now + _longestWait;

            return FollowUpStepRun.Wait(opensUtc < lookAgainUtc ? opensUtc.Value : lookAgainUtc);
        }

        // After an outage, a closed window or with an old start several steps can be overdue together. Only the latest
        // goes out: the ones before it would reach the same person at the same moment.
        if (followUp.Steps.Last(candidate => candidate.Status == FollowUpStepStatus.Scheduled && candidate.DueUtc <= now) is var latest && latest.Number != step.Number)
        {
            followUp = await CloseStepsBeforeAsync(claimed, latest.Number);

            if (followUp is null)
            {
                return FollowUpStepRun.Lost();
            }

            step = followUp.Steps.First(candidate => candidate.Number == latest.Number);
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

    // Two requests that schedule the same follow-up at the same moment don't see each other's, so both are kept. The newer
    // one stands for the record, as when the requests come one after the other, also when it has ended by now: the queue may
    // have claimed it first. One that had ended when this follow-up was scheduled is history, whatever its creation time.
    private async Task<bool> IsReplacedAsync(FollowUp followUp, CancellationToken cancellationToken)
    {
        var itemId = followUp.ItemId;
        var kind = followUp.Kind;
        var subject = followUp.Subject.ToString();
        var others = await _session.QueryIndex<FollowUpIndex>(
                index => index.Subject == subject && index.Kind == kind && index.ItemId != itemId,
                collection: FollowUpsConstants.CollectionName)
            .ListAsync(cancellationToken);
        var own = await _session.QueryIndex<FollowUpIndex>(index => index.ItemId == itemId, collection: FollowUpsConstants.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);

        if (own is null)
        {
            return false;
        }

        // Compared as the index keeps them both, with the id to settle a tie, so every node agrees which is newer.
        foreach (var other in others.Where(other => other.CreatedUtc > own.CreatedUtc ||
            (other.CreatedUtc == own.CreatedUtc && string.CompareOrdinal(other.ItemId, own.ItemId) > 0)))
        {
            if (await LoadAsync(other.ItemId, cancellationToken) is { } newer && (newer.IsOpen || newer.ClosedUtc > followUp.CreatedUtc))
            {
                return true;
            }
        }

        return false;
    }

    private async Task<FollowUpStepRun> CancelClaimedAsync(FollowUp claimed, string reason)
    {
        var now = _clock.UtcNow;
        var stored = await _queue.UpdateAsync(
            claimed.ItemId,
            item => IsHeld(item, claimed) && FollowUpTransitions.Cancel(item, reason, now),
            CancellationToken.None);

        if (stored is not null)
        {
            await _announcer.AnnounceAsync(FollowUpChangeKind.Canceled, stored);
        }

        return FollowUpStepRun.Lost();
    }

    private async Task<FollowUp> CloseStepsBeforeAsync(FollowUp claimed, int stepNumber)
    {
        var now = _clock.UtcNow;
        IReadOnlyList<FollowUpStep> closed = [];
        var stored = await _queue.UpdateAsync(claimed.ItemId, item =>
        {
            if (!IsHeld(item, claimed))
            {
                return false;
            }

            closed = FollowUpTransitions.CloseStepsBefore(item, stepNumber, S["A later step was due too, so only that one is sent."], now);

            return true;
        }, CancellationToken.None);

        if (stored is not null)
        {
            foreach (var step in closed)
            {
                if (step.Status == FollowUpStepStatus.Failed)
                {
                    _logger.LogError("Step {Step} of the follow-up {FollowUpId} ({Kind}) could not be sent before a later step was due, and is given up on.", step.Number, stored.ItemId, stored.Kind);
                }

                await _announcer.AnnounceAsync(step.Status == FollowUpStepStatus.Failed ? FollowUpChangeKind.StepFailed : FollowUpChangeKind.StepSkipped, stored, step);
            }
        }

        return stored;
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
