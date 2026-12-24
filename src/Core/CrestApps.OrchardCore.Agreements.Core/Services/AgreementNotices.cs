using CrestApps.OrchardCore.Agreements.Core.Indexes;
using CrestApps.OrchardCore.Agreements.Core.Models;
using CrestApps.OrchardCore.Agreements.Models;
using CrestApps.OrchardCore.Agreements.Services;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.WorkQueues;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OrchardCore.Environment.Shell.Scope;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Tells the observers of agreements what happened. A notice is saved in the change's own transaction and told right after
/// it is committed, each observer in a scope of its own; an observer that fails is told again later by the background
/// task, the others aren't.
/// </summary>
internal sealed class AgreementNotices
{
    private const int BatchSize = 50;
    private const int MaxBatches = 20;

    private static readonly TimeSpan _lease = TimeSpan.FromMinutes(5);
    private static readonly Func<int, TimeSpan> _backoff = LeasedWorkBackoff.Exponential(TimeSpan.FromMinutes(2), TimeSpan.FromHours(6));

    private readonly List<string> _pending = [];
    private readonly HashSet<string> _saved = new(StringComparer.Ordinal);
    private readonly ILeasedWorkQueue<AgreementNotice> _queue;
    private readonly IServiceProvider _services;
    private readonly IClock _clock;
    private readonly ILogger _logger;

    private bool _deferred;

    public AgreementNotices(ILeasedWorkQueue<AgreementNotice> queue, IServiceProvider services, IClock clock, ILogger<AgreementNotices> logger)
    {
        _queue = queue;
        _services = services;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>
    /// Adds a notice to the current transaction. It is told once the transaction is committed.
    /// </summary>
    /// <param name="notice">The notice.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task AddAsync(AgreementNotice notice, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(notice);

        // An agreement saved more than once in a transaction changed once.
        if (notice.Kind is AgreementNoticeKind.Created or AgreementNoticeKind.Updated && !_saved.Add(notice.AgreementId))
        {
            return;
        }

        notice.CreatedUtc = _clock.UtcNow;
        notice.NextAttemptUtc = notice.CreatedUtc;
        await _queue.EnqueueAsync(notice, cancellationToken);
        _pending.Add(notice.ItemId);

        if (!_deferred && ShellScope.Current is not null)
        {
            _deferred = true;

            // The commands tell their notices themselves; this tells those of an agreement saved in any other way. A
            // notice whose transaction was undone isn't found then.
            DeferredWork.Add("agreements.notices", async scope =>
            {
                var notices = scope.ServiceProvider.GetRequiredService<AgreementNotices>();

                foreach (var id in TakePending())
                {
                    await notices.TellAsync(id);
                }
            });
        }
    }

    /// <summary>
    /// Adds a notice of each period that closed, but for the ones that ended before the site kept them.
    /// </summary>
    /// <param name="agreement">The agreement.</param>
    /// <param name="periods">The periods.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task AddClosedAsync(Agreement agreement, IEnumerable<AgreementClosedPeriod> periods, CancellationToken cancellationToken = default)
    {
        foreach (var period in periods.Where(period => !period.IsHistory))
        {
            await AddAsync(new AgreementNotice { Kind = AgreementNoticeKind.PeriodClosed, AgreementId = agreement.ItemId, Period = period }, cancellationToken);
        }
    }

    /// <summary>
    /// Drops the notices of a transaction that was undone.
    /// </summary>
    public void Drop()
        => TakePending();

    /// <summary>
    /// Tells the notices added since the last time, once their transaction is committed. An observer that fails is logged
    /// and told again later.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>A task.</returns>
    public async Task TellPendingAsync(CancellationToken cancellationToken = default)
    {
        foreach (var id in TakePending())
        {
            await TellAsync(id, cancellationToken);
        }
    }

    /// <summary>
    /// Tells the notices that wait, such as after an observer failed or the site stopped before it told them.
    /// </summary>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>How many every observer has heard.</returns>
    public async Task<int> TellDueAsync(CancellationToken cancellationToken = default)
    {
        var told = 0;

        for (var batch = 0; batch < MaxBatches && !cancellationToken.IsCancellationRequested; batch++)
        {
            var claimed = await _queue.ClaimDueAsync(BatchSize, _lease, cancellationToken);

            foreach (var notice in claimed)
            {
                told += await TellAsync(notice, cancellationToken) ? 1 : 0;
            }

            if (claimed.Count < BatchSize)
            {
                break;
            }
        }

        return told;
    }

    private string[] TakePending()
    {
        // After an import of many agreements, the rest waits for the background task.
        var ids = _pending.Take(BatchSize).ToArray();
        _pending.Clear();
        _saved.Clear();

        return ids;
    }

    private async Task TellAsync(string id, CancellationToken cancellationToken = default)
    {
        try
        {
            if (await _queue.TryClaimAsync(id, _lease, cancellationToken) is { } claimed)
            {
                await TellAsync(claimed, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The change is saved; what it tells of waits for the background task.
            _logger.LogError(exception, "The agreement notice {NoticeId} couldn't be told and waits.", id);
        }
    }

    private async Task<bool> TellAsync(AgreementNotice notice, CancellationToken cancellationToken)
    {
        IReadOnlyList<string> observers = [];
        await AgreementScopes.RunAsync(_services, services =>
        {
            observers = [.. Named(services).Select(pair => pair.Name)];

            return Task.CompletedTask;
        });
        var told = new List<string>(notice.ToldTo ?? []);
        string error = null;

        foreach (var name in observers.Except(told, StringComparer.Ordinal).ToList())
        {
            try
            {
                await AgreementScopes.RunAsync(_services, async services =>
                {
                    if (Named(services).FirstOrDefault(pair => pair.Name == name).Observer is { } observer
                        && await services.GetRequiredService<IAgreementManager>().FindByIdAsync(notice.AgreementId, cancellationToken) is { } agreement)
                    {
                        await TellAsync(services, observer, agreement, notice, cancellationToken);
                    }
                });
                told.Add(name);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                _logger.LogError(exception, "The observer {Observer} failed on the {Kind} notice of the agreement {AgreementId}; it is told again later.", name, notice.Kind, notice.AgreementId);
                error = name + ": " + exception.Message;
            }
        }

        if (error is null)
        {
            await _queue.CompleteAsync(notice, cancellationToken: cancellationToken);

            return true;
        }

        if (await _queue.RetryAsync(notice, error, _backoff, update: item => item.ToldTo = told, cancellationToken: cancellationToken) == LeasedWorkItemStatus.DeadLettered)
        {
            _logger.LogError("The {Kind} notice {NoticeId} of the agreement {AgreementId} is given up: {Error}", notice.Kind, notice.ItemId, notice.AgreementId, error);
        }

        return false;
    }

    // Each observer by its type, with its place among those of the same type.
    private static IEnumerable<(string Name, IAgreementObserver Observer)> Named(IServiceProvider services)
        => services.GetServices<IAgreementObserver>()
            .GroupBy(observer => observer.GetType().FullName, StringComparer.Ordinal)
            .SelectMany(group => group.Select((observer, index) => (index == 0 ? group.Key : group.Key + "#" + index, observer)));

    private static async Task TellAsync(IServiceProvider services, IAgreementObserver observer, Agreement agreement, AgreementNotice notice, CancellationToken cancellationToken)
    {
        switch (notice.Kind)
        {
            case AgreementNoticeKind.Created:
                await observer.OnCreatedAsync(agreement, cancellationToken);
                break;
            case AgreementNoticeKind.Updated:
                await observer.OnUpdatedAsync(agreement, cancellationToken);
                break;
            case AgreementNoticeKind.StatusChanged:
                await observer.OnStatusChangedAsync(agreement, notice.From, notice.To, cancellationToken);
                break;
            case AgreementNoticeKind.Renewed when await services.GetRequiredService<IAgreementManager>().FindByIdAsync(notice.RelatedId, cancellationToken) is { } renewal:
                await observer.OnRenewedAsync(agreement, renewal, cancellationToken);
                break;
            case AgreementNoticeKind.Amended when await services.GetRequiredService<AgreementAmendmentStore>().FindByIdAsync(notice.RelatedId, cancellationToken) is { } amendment:
                await observer.OnAmendedAsync(agreement, amendment, cancellationToken);
                break;
            case AgreementNoticeKind.Expiring:
                await observer.OnExpiringAsync(agreement, cancellationToken);
                break;
            case AgreementNoticeKind.HoursUsed:
                await observer.OnHoursUsedAsync(agreement, notice.Percent, new AgreementBalance
                {
                    PeriodStart = notice.Balance.PeriodStart,
                    PeriodEnd = notice.Balance.PeriodEnd,
                    CoveredMinutes = notice.Balance.CoveredMinutes,
                    UsedMinutes = notice.Balance.UsedMinutes,
                }, cancellationToken);
                break;
            case AgreementNoticeKind.ThresholdReached:
                await observer.OnThresholdReachedAsync(agreement, notice.Entitlement, notice.Percent, cancellationToken);
                break;
            case AgreementNoticeKind.ToppedUp:
                await observer.OnToppedUpAsync(agreement, notice.Entitlement, notice.Purchase, cancellationToken);
                break;
            case AgreementNoticeKind.TopUpFailed:
                await observer.OnTopUpFailedAsync(agreement, notice.Entitlement, notice.Purchase, notice.Reason, cancellationToken);
                break;
            case AgreementNoticeKind.PeriodClosed:
                await observer.OnPeriodClosedAsync(agreement, notice.Period, cancellationToken);
                break;
            case AgreementNoticeKind.LateUsage:
                await observer.OnLateUsageAsync(agreement, notice.LateAdjustment, cancellationToken);
                break;
            case AgreementNoticeKind.MilestoneBillable when agreement.Milestones?.Find(milestone => milestone.Id == notice.RelatedId) is { } milestone:
                await observer.OnMilestoneBillableAsync(agreement, milestone, cancellationToken);
                break;
            case AgreementNoticeKind.RenewalFailed:
                await observer.OnRenewalFailedAsync(agreement, notice.Reason, cancellationToken);
                break;
        }
    }
}
