using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.FollowUps.Services;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.Localization;
using OrchardCore;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Schedules, pauses, resumes and cancels follow-ups in the caller's unit of work. A follow-up is its own item on the
/// leased work queue: scheduling enqueues it due at its first step. The queue saves it too, at any moment, so a pause,
/// resume or cancellation is not written to it in the caller's session, where it could fail the caller's save: it is
/// added as a requested change and applied after that save (<see cref="FollowUpRequestedChanges"/>).
/// </summary>
public sealed class DefaultFollowUpService : IFollowUpService
{
    private const int MaxListed = 200;

    private readonly ISession _session;
    private readonly ILeasedWorkQueue<FollowUp> _queue;
    private readonly IFollowUpKindCatalog _kinds;
    private readonly FollowUpSendWindowService _sendWindows;
    private readonly FollowUpRequestedChanges _changes;
    private readonly IEnumerable<IFollowUpObserver> _observers;
    private readonly IPartyDirectory _parties;
    private readonly IClock _clock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultFollowUpService"/> class.
    /// </summary>
    /// <param name="session">The caller's session.</param>
    /// <param name="queue">The follow-up queue.</param>
    /// <param name="kinds">The registered kinds and their settings.</param>
    /// <param name="sendWindows">The time zone and send window rules.</param>
    /// <param name="changes">The changes asked for, which are applied after the caller's save.</param>
    /// <param name="observers">The observers of follow-up changes.</param>
    /// <param name="parties">The kinds of party a recipient can be.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public DefaultFollowUpService(
        ISession session,
        ILeasedWorkQueue<FollowUp> queue,
        IFollowUpKindCatalog kinds,
        FollowUpSendWindowService sendWindows,
        FollowUpRequestedChanges changes,
        IEnumerable<IFollowUpObserver> observers,
        IPartyDirectory parties,
        IClock clock,
        IStringLocalizer<DefaultFollowUpService> stringLocalizer)
    {
        _session = session;
        _queue = queue;
        _kinds = kinds;
        _sendWindows = sendWindows;
        _changes = changes;
        _observers = observers;
        _parties = parties;
        _clock = clock;
        S = stringLocalizer;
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

        if (request.Subject.Kind.Length > FollowUpsConstants.MaxSubjectKindLength ||
            request.Subject.ToString().Length > FollowUpsConstants.MaxSubjectLength)
        {
            throw new ArgumentException($"The record of a follow-up is written as 'Kind:Id' in at most {FollowUpsConstants.MaxSubjectLength} characters, {FollowUpsConstants.MaxSubjectKindLength} of them for the kind.", nameof(request));
        }

        if (request.Recipient.ToString().Length > FollowUpsConstants.MaxRecipientLength)
        {
            throw new ArgumentException($"The recipient of a follow-up is written as 'Kind:Id' in at most {FollowUpsConstants.MaxRecipientLength} characters.", nameof(request));
        }

        var settings = await _kinds.GetSettingsAsync(kind.Name, cancellationToken);

        // Read before anything is added to the session: a query saves what was added first, and the database would stay
        // locked for the queue until the caller saves.
        var open = await ListOpenAsync(kind.Name, request.Subject, cancellationToken);
        var sequence = await GetNextSequenceAsync(kind.Name, request.Subject, open, cancellationToken);

        // Scheduling again starts over: the open follow-up of the same kind and record goes first. Only the ones the sequence
        // was worked out from are canceled. Another request may have saved one since, and if that one has the higher sequence
        // it replaces this one, so it has to stay.
        foreach (var earlier in open)
        {
            await CancelAsync(earlier, S["Scheduled again."], actor: null, cancellationToken);
        }

        if (settings is null || !settings.Enabled)
        {
            return null;
        }

        var offsets = request.Offsets is { Count: > 0 } ? request.Offsets : settings.Offsets;
        var timeZoneId = await _sendWindows.GetTimeZoneIdAsync();
        var anchorUtc = DateTime.SpecifyKind(request.AnchorUtc == default ? _clock.UtcNow : request.AnchorUtc, DateTimeKind.Utc);
        var now = _clock.UtcNow;
        var steps = kind.BeforeAnchor
            ? FollowUpSchedules.BuildStepsBefore(anchorUtc, offsets ?? [], timeZoneId, now)
            : FollowUpSchedules.BuildSteps(anchorUtc, offsets ?? [], timeZoneId);

        if (steps.Count == 0)
        {
            return null;
        }

        var followUp = new FollowUp
        {
            ItemId = IdGenerator.GenerateId(),
            Kind = kind.Name,
            Subject = request.Subject,
            Recipient = FollowUpRecipients.Normalize(_parties, request.Recipient),
            AnchorUtc = anchorUtc,
            State = FollowUpState.Active,
            Steps = [.. steps],
            Data = new Dictionary<string, string>(request.Data ?? new Dictionary<string, string>(), StringComparer.OrdinalIgnoreCase),
            CreatedBy = request.CreatedBy,
            CreatedUtc = now,
            Sequence = sequence,
            NextAttemptUtc = steps[0].DueUtc,
        };

        await _queue.EnqueueAsync(followUp, cancellationToken);

        foreach (var observer in _observers)
        {
            await observer.OnChangedAsync(new FollowUpChange
            {
                Kind = FollowUpChangeKind.Scheduled,
                FollowUp = followUp,
                Actor = request.CreatedBy,
            }, cancellationToken);
        }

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
    public async Task<int> CancelAllAsync(RecordRef subject, string reason = null, CancellationToken cancellationToken = default)
    {
        var count = 0;

        foreach (var followUp in await ListOpenAsync(subject, cancellationToken))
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

        return followUp.IsOpen && await RequestAsync(followUp, FollowUpChangeKind.Canceled, reason, actor, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> PauseAsync(FollowUp followUp, string reason = null, string actor = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(followUp);

        return followUp.State == FollowUpState.Active && await RequestAsync(followUp, FollowUpChangeKind.Paused, reason, actor, cancellationToken);
    }

    /// <inheritdoc/>
    public async Task<bool> ResumeAsync(FollowUp followUp, string actor = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(followUp);

        return followUp.State == FollowUpState.Paused && await RequestAsync(followUp, FollowUpChangeKind.Resumed, reason: null, actor, cancellationToken);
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

    // Names are compared without regard to case, which not every database does.
    private async Task<IReadOnlyList<FollowUp>> ListOpenAsync(string kind, RecordRef subject, CancellationToken cancellationToken)
        => string.IsNullOrEmpty(kind)
            ? []
            : [.. (await ListOpenAsync(subject, cancellationToken)).Where(followUp => string.Equals(followUp.Kind, kind, StringComparison.OrdinalIgnoreCase))];

    private async Task<IReadOnlyList<FollowUp>> ListOpenAsync(RecordRef subject, CancellationToken cancellationToken)
    {
        if (subject.IsEmpty)
        {
            return [];
        }

        var key = subject.ToString();
        var active = nameof(FollowUpState.Active);
        var paused = nameof(FollowUpState.Paused);

        return [.. await _session.Query<FollowUp, FollowUpIndex>(
                index => index.Subject == key && (index.State == active || index.State == paused),
                collection: FollowUpsConstants.CollectionName)
            .ListAsync(cancellationToken)];
    }

    // Later than every follow-up this request can see, whatever the clocks of the nodes that scheduled those said. Only two
    // requests that don't see each other's can get the same number, and then the ids settle it (FollowUpStepRunner).
    private async Task<long> GetNextSequenceAsync(string kind, RecordRef subject, IReadOnlyList<FollowUp> open, CancellationToken cancellationToken)
    {
        var key = subject.ToString();
        var last = await _session.QueryIndex<FollowUpIndex>(index => index.Subject == key && index.Kind == kind, collection: FollowUpsConstants.CollectionName)
            .OrderByDescending(index => index.Sequence)
            .FirstOrDefaultAsync(cancellationToken);

        return open.Select(followUp => followUp.Sequence).Append(last?.Sequence ?? 0).Select(sequence => sequence + 1).Append(_clock.UtcNow.Ticks).Max();
    }

    private async Task<bool> RequestAsync(FollowUp followUp, FollowUpChangeKind kind, string reason, string actor, CancellationToken cancellationToken)
    {
        await _changes.RequestAsync(followUp, kind, reason, actor, cancellationToken);

        return true;
    }
}
