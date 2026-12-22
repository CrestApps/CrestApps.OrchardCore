using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.FollowUps.Core.Models;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;
using YesSql;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Keeps the pauses, resumes and cancellations people and modules ask for, and applies them to the follow-ups. Asking
/// adds a record in the caller's unit of work, so it is saved, or rolled back, with the caller's own change and can't
/// conflict with the queue. It is applied when the caller's scope ends, and at the latest before the queue sends the next
/// step of that follow-up.
/// </summary>
public sealed class FollowUpRequestedChanges
{
    private const int MaxPerRun = 500;

    private readonly ISession _session;
    private readonly IStore _store;
    private readonly ILeasedWorkQueue<FollowUp> _queue;
    private readonly FollowUpAnnouncer _announcer;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpRequestedChanges"/> class.
    /// </summary>
    /// <param name="session">The caller's session, which a change is asked for in.</param>
    /// <param name="store">The store, which the changes are read and removed through in sessions of their own.</param>
    /// <param name="queue">The follow-up queue, which the changes are applied through.</param>
    /// <param name="announcer">Tells the observers about the applied changes.</param>
    /// <param name="clock">The clock.</param>
    /// <param name="logger">The logger.</param>
    public FollowUpRequestedChanges(
        ISession session,
        IStore store,
        ILeasedWorkQueue<FollowUp> queue,
        FollowUpAnnouncer announcer,
        IClock clock,
        ILogger<FollowUpRequestedChanges> logger)
    {
        _session = session;
        _store = store;
        _queue = queue;
        _announcer = announcer;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Asks for a change of a follow-up in the caller's unit of work.
    /// </summary>
    /// <param name="followUp">The follow-up.</param>
    /// <param name="kind">Paused, resumed or canceled.</param>
    /// <param name="reason">Why; optional.</param>
    /// <param name="actor">The id of the user who asks, or <see langword="null"/> when code does.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public async Task RequestAsync(FollowUp followUp, FollowUpChangeKind kind, string reason, string actor, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(followUp);

        await AddAsync(new FollowUpRequestedChange
        {
            FollowUpId = followUp.ItemId,
            Kind = kind,
            Reason = reason,
            Actor = actor,
        }, cancellationToken);
    }

    /// <summary>
    /// Asks for the personal data of a follow-up to be erased in the caller's unit of work. An open one is canceled too, so
    /// that nothing more is sent to the person.
    /// </summary>
    /// <param name="followUp">The follow-up.</param>
    /// <param name="reason">Why an open one is canceled.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>A task.</returns>
    public async Task RequestErasureAsync(FollowUp followUp, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(followUp);

        await AddAsync(new FollowUpRequestedChange
        {
            FollowUpId = followUp.ItemId,
            Kind = FollowUpChangeKind.Canceled,
            ErasesPersonalData = true,
            Reason = reason,
        }, cancellationToken);
    }

    /// <summary>
    /// Applies the saved changes, oldest first. One that can't be applied now is logged and left for the next run.
    /// </summary>
    /// <param name="followUpId">The follow-up to apply the changes of, or <see langword="null"/> for every follow-up.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many changes were found.</returns>
    public async Task<int> ApplyAsync(string followUpId = null, CancellationToken cancellationToken = default)
    {
        var changes = await ListAsync(followUpId, cancellationToken);
        var failed = new HashSet<string>(StringComparer.Ordinal);

        foreach (var change in changes)
        {
            // The changes of one follow-up keep their order.
            if (failed.Contains(change.FollowUpId))
            {
                continue;
            }

            try
            {
                await ApplyAsync(change);
            }
            catch (Exception exception) when (followUpId is null)
            {
                failed.Add(change.FollowUpId);
                _logger.LogError(exception, "The change {Change} of the follow-up {FollowUpId} could not be applied and is tried again.", change.Kind, change.FollowUpId);
            }
        }

        return changes.Count;
    }

    private async Task AddAsync(FollowUpRequestedChange change, CancellationToken cancellationToken)
    {
        change.ItemId = IdGenerator.GenerateId();
        change.RequestedUtc = _clock.UtcNow;

        await _session.SaveAsync(change, collection: FollowUpsConstants.CollectionName, cancellationToken: cancellationToken);

        // Runs once the caller's scope has saved. When that save failed there is nothing to apply.
        var followUpId = change.FollowUpId;
        ShellScope.AddDeferredTask(scope => scope.ServiceProvider.GetRequiredService<FollowUpRequestedChanges>().ApplyAsync(followUpId));
    }

    private async Task ApplyAsync(FollowUpRequestedChange change)
    {
        var changed = false;
        var stored = await _queue.UpdateAsync(change.FollowUpId, followUp =>
        {
            // Another node may have applied it a moment ago, and others after it.
            if (followUp.AppliedChangeIds.Contains(change.ItemId))
            {
                return false;
            }

            changed = FollowUpTransitions.Apply(followUp, change);

            return true;
        }, CancellationToken.None);

        // Told before the request is removed, since that may fail; whoever finds the request again sees that it was applied,
        // and only removes it.
        if (stored is not null && changed)
        {
            await _announcer.AnnounceAsync(change.Kind, stored, actor: change.Actor);

            if (stored.State == FollowUpState.Completed)
            {
                await _announcer.AnnounceAsync(FollowUpChangeKind.Completed, stored, actor: change.Actor);
            }
        }

        try
        {
            await RemoveAsync(change.ItemId);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "The applied change {Change} of the follow-up {FollowUpId} could not be removed and is removed by the next run.", change.Kind, change.FollowUpId);
        }
    }

    private async Task<IReadOnlyList<FollowUpRequestedChange>> ListAsync(string followUpId, CancellationToken cancellationToken)
    {
        await using var session = _store.CreateSession();

        var changes = session.Query<FollowUpRequestedChange, FollowUpRequestedChangeIndex>(collection: FollowUpsConstants.CollectionName);

        if (followUpId is not null)
        {
            changes = changes.Where(index => index.FollowUpId == followUpId);
        }

        return [.. await changes.OrderBy(index => index.RequestedUtc).ThenBy(index => index.Id).Take(MaxPerRun).ListAsync(cancellationToken)];
    }

    private async Task RemoveAsync(string itemId)
    {
        await using var session = _store.CreateSession();

        var change = await session.Query<FollowUpRequestedChange, FollowUpRequestedChangeIndex>(index => index.ItemId == itemId, collection: FollowUpsConstants.CollectionName)
            .FirstOrDefaultAsync();

        if (change is not null)
        {
            session.Delete(change, FollowUpsConstants.CollectionName);

            await session.SaveChangesAsync();
        }
    }
}
