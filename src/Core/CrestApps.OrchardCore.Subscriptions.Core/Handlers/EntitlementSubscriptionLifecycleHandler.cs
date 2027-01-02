using CrestApps.Core;
using CrestApps.OrchardCore.Subscriptions.Core.Services;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.WorkQueues;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Subscriptions.Core.Handlers;

/// <summary>
/// Grants and takes back what a subscription entitles its owner to, whenever the subscription's state
/// changes.
/// </summary>
/// <remarks>
/// Without this, a subscription is only a billing record: somebody pays and nothing about the site changes,
/// and somebody stops paying and keeps everything. What makes it act at the right moment is that access is
/// decided by whether the agreement is <em>current</em>, not by its status. A customer who cancels mid-cycle
/// keeps what they paid for, and one whose card failed last night keeps it through the grace window; only
/// when the agreement genuinely stops being current is anything taken away.
///
/// A failing applier is logged and does not roll the transition back. The agreement's state is the fact; a
/// role that could not be removed is a side effect to try again (<see cref="SubscriptionEntitlementWork"/>), not
/// a reason to pretend the subscription is still active.
/// </remarks>
public sealed class EntitlementSubscriptionLifecycleHandler : SubscriptionLifecycleHandlerBase
{
    private static readonly TimeSpan _firstRetry = TimeSpan.FromMinutes(1);

    private readonly SubscriptionEntitlementRunner _runner;
    private readonly ILeasedWorkQueue<SubscriptionEntitlementWork> _retries;
    private readonly IClock _clock;

    /// <summary>
    /// Initializes a new instance of the <see cref="EntitlementSubscriptionLifecycleHandler"/> class.
    /// </summary>
    /// <param name="runner">Grants and takes back.</param>
    /// <param name="retries">What is tried again.</param>
    /// <param name="clock">The clock.</param>
    public EntitlementSubscriptionLifecycleHandler(
        SubscriptionEntitlementRunner runner,
        ILeasedWorkQueue<SubscriptionEntitlementWork> retries,
        IClock clock)
    {
        _runner = runner;
        _retries = retries;
        _clock = clock;
    }

    /// <inheritdoc/>
    public override async Task ChangedAsync(SubscriptionLifecycleContext context)
    {
        var removed = context?.PlanChanged?.RemovedEntitlements ?? [];

        if (context?.Subscription is not { } subscription ||
            (subscription.Entitlements.Count == 0 && removed.Count == 0) ||
            await _runner.RunAsync(subscription, removed) is { Count: 0 })
        {
            return;
        }

        // A subscriber who paid must not wait for the next change of their agreement, which can be a month away.
        await _retries.EnqueueAsync(new SubscriptionEntitlementWork
        {
            ItemId = UniqueId.GenerateId(),
            SubscriptionId = subscription.ItemId,
            Removed = [.. removed],
            NextAttemptUtc = _clock.UtcNow + _firstRetry,
        });
    }
}
