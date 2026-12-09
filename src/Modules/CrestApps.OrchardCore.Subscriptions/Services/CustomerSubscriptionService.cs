using CrestApps.OrchardCore.Subscriptions.Models;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// A customer's own subscriptions, shared by their subscription pages (<c>AccountSubscriptionsController</c>,
/// <c>MySubscriptionsController</c>) and the AI tools <c>listMySubscriptions</c> and <c>cancelMySubscription</c>. A
/// subscription is looked up and then its owner checked, which stops one customer from reaching another's by guessing
/// an id: someone else's reads as not found.
/// </summary>
public sealed class CustomerSubscriptionService
{
    private readonly ISubscriptionManager _subscriptionManager;
    private readonly ISubscriptionLifecycleService _lifecycleService;

    /// <summary>
    /// Initializes a new instance of the <see cref="CustomerSubscriptionService"/> class.
    /// </summary>
    /// <param name="subscriptionManager">The subscription manager.</param>
    /// <param name="lifecycleService">The service that owns every subscription transition.</param>
    public CustomerSubscriptionService(ISubscriptionManager subscriptionManager, ISubscriptionLifecycleService lifecycleService)
    {
        _subscriptionManager = subscriptionManager;
        _lifecycleService = lifecycleService;
    }

    /// <summary>
    /// Lists a customer's subscriptions: the ones still running first, then the ones whose paid period ends last.
    /// </summary>
    /// <param name="ownerId">The customer's user id.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The subscriptions; none for an empty user id.</returns>
    public async Task<IReadOnlyList<Subscription>> ListOwnAsync(string ownerId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(ownerId))
        {
            return [];
        }

        return [.. (await _subscriptionManager.GetByOwnerAsync(ownerId, cancellationToken))
            .OrderBy(subscription => subscription.Status is SubscriptionStatus.Canceled or SubscriptionStatus.Expired ? 1 : 0)
            .ThenByDescending(subscription => subscription.CurrentPeriodEndUtc)];
    }

    /// <summary>
    /// Finds one of a customer's own subscriptions.
    /// </summary>
    /// <param name="ownerId">The customer's user id.</param>
    /// <param name="subscriptionId">The subscription's id.</param>
    /// <returns>The subscription, or <see langword="null"/> when it doesn't exist or is someone else's.</returns>
    public async Task<Subscription> FindOwnAsync(string ownerId, string subscriptionId)
    {
        if (string.IsNullOrEmpty(ownerId) || string.IsNullOrEmpty(subscriptionId))
        {
            return null;
        }

        var subscription = await _subscriptionManager.FindByIdAsync(subscriptionId);

        return subscription is not null && string.Equals(subscription.OwnerId, ownerId, StringComparison.Ordinal)
            ? subscription
            : null;
    }

    /// <summary>
    /// Cancels one of the customer's own subscriptions, recorded as canceled by the subscriber.
    /// </summary>
    /// <param name="subscription">The subscription, from <see cref="FindOwnAsync"/>.</param>
    /// <param name="atPeriodEnd">Whether access runs to the end of the period already paid for.</param>
    /// <param name="reason">The reason recorded.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The subscription after the change.</returns>
    public Task<Subscription> CancelOwnAsync(Subscription subscription, bool atPeriodEnd, string reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);

        return _lifecycleService.CancelAsync(subscription.ItemId, atPeriodEnd, reason, subscription.OwnerId, cancellationToken);
    }
}
