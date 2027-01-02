using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.WorkQueues;
using CrestApps.OrchardCore.YesSql.Core.WorkQueues;

namespace CrestApps.OrchardCore.Subscriptions.Core.Services;

/// <summary>
/// Tries again what an agreement could not be granted, or what could not be taken back. It goes by what the agreement is
/// now, so an old failure never grants what has ended since.
/// </summary>
public sealed class SubscriptionEntitlementWorkHandler : ILeasedWorkHandler<SubscriptionEntitlementWork>
{
    private readonly ISubscriptionManager _subscriptions;
    private readonly SubscriptionEntitlementRunner _runner;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubscriptionEntitlementWorkHandler"/> class.
    /// </summary>
    /// <param name="subscriptions">The agreements.</param>
    /// <param name="runner">Grants and takes back.</param>
    public SubscriptionEntitlementWorkHandler(ISubscriptionManager subscriptions, SubscriptionEntitlementRunner runner)
    {
        _subscriptions = subscriptions;
        _runner = runner;
    }

    /// <inheritdoc/>
    public async Task<LeasedWorkOutcome> HandleAsync(SubscriptionEntitlementWork work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        if (await _subscriptions.FindByIdAsync(work.SubscriptionId, cancellationToken) is not { } subscription)
        {
            return LeasedWorkOutcome.Done;
        }

        // What succeeded before is granted again, which changes nothing. An error has the queue wait longer each time.
        return await _runner.RunAsync(subscription, work.Removed.Where(entitlement => !IsGranted(subscription, entitlement))) is { Count: > 0 } failed
            ? throw new InvalidOperationException($"The entitlements of the subscription '{subscription.ItemId}' failed again: {string.Join(", ", failed)}.")
            : LeasedWorkOutcome.Done;
    }

    // The subscriber may have changed back since.
    private static bool IsGranted(Subscription subscription, SubscriptionEntitlement removed)
        => subscription.Entitlements.Any(entitlement =>
            string.Equals(entitlement.Kind, removed.Kind, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(entitlement.Value, removed.Value, StringComparison.OrdinalIgnoreCase));
}
