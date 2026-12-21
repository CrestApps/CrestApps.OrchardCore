using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.WorkQueues;
using OrchardCore;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Schedules, pauses, resumes and cancels follow-ups in the caller's unit of work. A follow-up is its own item on the
/// leased work queue: scheduling enqueues it due at its first step, pausing and canceling take it off the queue, and
/// resuming puts it back due at its next step. Every save checks the stored version, so a change never overwrites a
/// step the queue has just sent.
/// </summary>
public sealed class DefaultFollowUpService : IFollowUpService
{
    private const int MaxListed = 200;

    private readonly ISession _session;
    private readonly ILeasedWorkQueue<FollowUp> _queue;
    private readonly IFollowUpKindCatalog _kinds;
    private readonly FollowUpSendWindowService _sendWindows;
    private readonly IEnumerable<IFollowUpObserver> _observers;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultFollowUpService"/> class.
    /// </summary>
    /// <param name="session">The caller's session.</param>
    /// <param name="queue">The follow-up queue.</param>
    /// <param name="kinds">The registered kinds and their settings.</param>
    /// <param name="sendWindows">The time zone and send window rules.</param>
    /// <param name="observers">The observers of follow-up changes.</param>
    /// <param name="clock">The clock.</param>
    public DefaultFollowUpService(
        ISession session,
        ILeasedWorkQueue<FollowUp> queue,
        IFollowUpKindCatalog kinds,
        FollowUpSendWindowService sendWindows,
        IEnumerable<IFollowUpObserver> observers,
        IClock clock)
    {
        _session = session;
        _queue = queue;
        _kinds = kinds;
        _sendWindows = sendWindows;
        _observers = observers;
        _clock = clock;
    }

    /// <inheritdoc/>
    public async Task<FollowUp> ScheduleAsync(FollowUpRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (_kinds.Find(request.Kind) is not { } kind)
        {
            throw new ArgumentException($"No module registers the follow-up kind '{request.Kind}'.", nameof(request));
        }

        if (request.Subject.IsEmpty)
        {
            throw new ArgumentException("A follow-up needs the record it is about.", nameof(request));
        }

        var settings = await _kinds.GetSettingsAsync(kind.Name, cancellationToken);

        // Scheduling again starts over: the open follow-up of the same kind and record goes first.
        await CancelAsync(kind.Name, request.Subject, "Scheduled again.", cancellationToken);

        if (settings is null || !settings.Enabled)
        {
            return null;
        }

        var offsets = request.Offsets is { Count: > 0 } ? request.Offsets : settings.Offsets;
        var timeZoneId = await _sendWindows.GetTimeZoneIdAsync();
        var anchorUtc = DateTime.SpecifyKind(request.AnchorUtc == default ? _clock.UtcNow : request.AnchorUtc, DateTimeKind.Utc);
        var steps = FollowUpSchedules.BuildSteps(anchorUtc, offsets ?? [], timeZoneId);

        if (steps.Count == 0)
        {
            return null;
        }

        var now = _clock.UtcNow;
        var followUp = new FollowUp
        {
            ItemId = IdGenerator.GenerateId(),
            Kind = kind.Name,
            Subject = request.Subject,
            Recipient = request.Recipient,
            AnchorUtc = anchorUtc,
            State = FollowUpState.Active,
            Steps = [.. steps],
            Data = new Dictionary<string, string>(request.Data ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase),
            CreatedBy = request.CreatedBy,
            CreatedUtc = now,
            NextAttemptUtc = steps[0].DueUtc,
        };

        await _queue.EnqueueAsync(followUp, cancellationToken);
        await NotifyAsync(FollowUpChangeKind.Scheduled, followUp, request.CreatedBy, cancellationToken);

        return followUp;
    }

    /// <inheritdoc/>
    public async Task<int> CancelAsync(string kind, RecordRef subject, string reason = null, CancellationToken cancellationToken = default)
    {
        var count = 0;

        foreach (var followUp in await ListOpenAsync(kind, subject, cancellationToken))
        {
            if (await CancelAsync(followUp, reason, actor: null, cancellationToken))
            {
                count++;
            }
        }

        return count;
    }

    /// <inheritdoc/>
    public async Task<int> PauseAsync(string kind, RecordRef subject, string reason = null, CancellationToken cancellationToken = default)
    {
        var count = 0;

        foreach (var followUp in await ListOpenAsync(kind, subject, cancellationToken))
        {
            if (await PauseAsync(followUp, reason, actor: null, cancellationToken))
            {
                count++;
            }
        }

        return count;
    }

    /// <inheritdoc/>
    public async Task<int> ResumeAsync(string kind, RecordRef subject, CancellationToken cancellationToken = default)
    {
        var count = 0;

        foreach (var followUp in await ListOpenAsync(kind, subject, cancellationToken))
        {
            if (await ResumeAsync(followUp, actor: null, cancellationToken))
            {
                count++;
            }
        }

        return count;
    }

    /// <inheritdoc/>
    public async Task<bool> CancelAsync(FollowUp followUp, string reason = null, string actor = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(followUp);

        if (!followUp.IsOpen)
        {
            return false;
        }

        var now = _clock.UtcNow;

        FollowUpTransitions.Cancel(followUp, reason, now);
        TakeOffQueue(followUp, now);

        await SaveAsync(followUp, cancellationToken);
        await NotifyAsync(FollowUpChangeKind.Canceled, followUp, actor, cancellationToken);

        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> PauseAsync(FollowUp followUp, string reason = null, string actor = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(followUp);

        if (followUp.State != FollowUpState.Active)
        {
            return false;
        }

        var now = _clock.UtcNow;

        followUp.State = FollowUpState.Paused;
        followUp.StateReason = reason;
        followUp.PausedUtc = now;
        TakeOffQueue(followUp, now);

        await SaveAsync(followUp, cancellationToken);
        await NotifyAsync(FollowUpChangeKind.Paused, followUp, actor, cancellationToken);

        return true;
    }

    /// <inheritdoc/>
    public async Task<bool> ResumeAsync(FollowUp followUp, string actor = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(followUp);

        if (followUp.State != FollowUpState.Paused)
        {
            return false;
        }

        var now = _clock.UtcNow;

        // The steps still to come move later by the time the follow-up was paused, so they keep their spacing.
        if (followUp.PausedUtc is { } pausedUtc && now > pausedUtc)
        {
            var paused = now - pausedUtc;

            foreach (var step in followUp.Steps.Where(step => step.Status == FollowUpStepStatus.Scheduled))
            {
                step.DueUtc = DateTime.SpecifyKind(step.DueUtc + paused, DateTimeKind.Utc);
            }
        }

        var next = followUp.GetNextStep();

        followUp.StateReason = null;
        followUp.PausedUtc = null;

        if (next is null)
        {
            FollowUpTransitions.Complete(followUp, now);
            TakeOffQueue(followUp, now);
        }
        else
        {
            followUp.State = FollowUpState.Active;
            followUp.Status = LeasedWorkItemStatus.Pending;
            followUp.OwnerToken = null;
            followUp.AttemptCount = 0;
            followUp.LastError = null;

            // A step that was being sent when the follow-up was paused may still be on its way: its lease is waited out,
            // so that what became of it is recorded before the queue looks at the follow-up again.
            followUp.NextAttemptUtc = new[] { next.DueUtc, now, followUp.NextAttemptUtc }.Max();
        }

        followUp.ModifiedUtc = now;

        await SaveAsync(followUp, cancellationToken);
        await NotifyAsync(FollowUpChangeKind.Resumed, followUp, actor, cancellationToken);

        if (followUp.State == FollowUpState.Completed)
        {
            await NotifyAsync(FollowUpChangeKind.Completed, followUp, actor, cancellationToken);
        }

        return true;
    }

    /// <inheritdoc/>
    public async Task<FollowUp> FindByIdAsync(string followUpId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(followUpId))
        {
            return null;
        }

        return await _session.Query<FollowUp, FollowUpIndex>(index => index.ItemId == followUpId, collection: FollowUpsConstants.CollectionName)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<FollowUp>> ListBySubjectAsync(RecordRef subject, CancellationToken cancellationToken = default)
    {
        if (subject.IsEmpty)
        {
            return [];
        }

        var key = subject.ToString();

        return [.. await _session.Query<FollowUp, FollowUpIndex>(index => index.Subject == key, collection: FollowUpsConstants.CollectionName)
            .OrderByDescending(index => index.CreatedUtc)
            .ThenByDescending(index => index.Id)
            .Take(MaxListed)
            .ListAsync(cancellationToken)];
    }

    private async Task<IReadOnlyList<FollowUp>> ListOpenAsync(string kind, RecordRef subject, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(kind) || subject.IsEmpty)
        {
            return [];
        }

        var key = subject.ToString();
        var active = nameof(FollowUpState.Active);
        var paused = nameof(FollowUpState.Paused);

        return [.. await _session.Query<FollowUp, FollowUpIndex>(
                index => index.Subject == key && index.Kind == kind && (index.State == active || index.State == paused),
                collection: FollowUpsConstants.CollectionName)
            .ListAsync(cancellationToken)];
    }

    // A paused, canceled or completed follow-up is settled on the queue, so no worker claims it. A worker that is sending
    // a step right now loses its claim; it still records the step (FollowUpStepRunner). When its lease ends is kept in
    // NextAttemptUtc for a resume to wait for.
    private static void TakeOffQueue(FollowUp followUp, DateTime now)
    {
        followUp.Status = LeasedWorkItemStatus.Completed;
        followUp.OwnerToken = null;
        followUp.ModifiedUtc = now;
    }

    private Task SaveAsync(FollowUp followUp, CancellationToken cancellationToken)
        => _session.SaveAsync(followUp, checkConcurrency: true, collection: FollowUpsConstants.CollectionName, cancellationToken: cancellationToken);

    private async Task NotifyAsync(FollowUpChangeKind kind, FollowUp followUp, string actor, CancellationToken cancellationToken)
    {
        var change = new FollowUpChange
        {
            Kind = kind,
            FollowUp = followUp,
            Actor = actor,
        };

        foreach (var observer in _observers)
        {
            await observer.OnChangedAsync(change, cancellationToken);
        }
    }
}
