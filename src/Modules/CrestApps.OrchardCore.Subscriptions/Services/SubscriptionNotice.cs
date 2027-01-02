using CrestApps.OrchardCore.Subscriptions.Models;

namespace CrestApps.OrchardCore.Subscriptions.Services;

/// <summary>
/// What an e-mail to a subscriber can say about their subscription. Times are in the site's time zone.
/// </summary>
internal sealed class SubscriptionNotice
{
    /// <summary>
    /// Gets the subscription.
    /// </summary>
    public Subscription Subscription { get; init; }

    /// <summary>
    /// Gets the name of the subscriber, when it is known.
    /// </summary>
    public string SubscriberName { get; init; }

    /// <summary>
    /// Gets the page where what is owed is paid without signing in, or <see langword="null"/>.
    /// </summary>
    public string PayUrl { get; init; }

    /// <summary>
    /// Gets the subscriber's own subscriptions, or <see langword="null"/> for a guest.
    /// </summary>
    public string AccountUrl { get; init; }

    /// <summary>
    /// Gets a value indicating whether <see cref="PayUrl"/> changes the card of the subscription.
    /// </summary>
    public bool ChangesCard { get; init; }

    /// <summary>
    /// Gets when an unpaid subscription ends.
    /// </summary>
    public DateTime? GraceEnds { get; init; }

    /// <summary>
    /// Gets when the free trial ends.
    /// </summary>
    public DateTime? TrialEnds { get; init; }
}
