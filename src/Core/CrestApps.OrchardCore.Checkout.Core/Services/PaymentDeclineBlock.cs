namespace CrestApps.OrchardCore.Checkout.Core.Services;

/// <summary>
/// What the card-testing protection blocked, as staff may read it: never a raw address.
/// </summary>
public sealed class PaymentDeclineBlock
{
    /// <summary>
    /// Gets the attempt policy whose limit was reached, such as <c>payment-decline-network</c>.
    /// </summary>
    public string Policy { get; init; }

    /// <summary>
    /// Gets who was blocked: a network masked to its /24 (an IPv6 network is its /64), a customer's user id, an IPv6 site,
    /// an agent platform, or the store.
    /// </summary>
    public string Blocked { get; init; }

    /// <summary>
    /// Gets the declines that reached the limit, or <see langword="null"/> when the policy isn't known.
    /// </summary>
    public int? Declines { get; init; }

    /// <summary>
    /// Gets the window the declines were counted in.
    /// </summary>
    public TimeSpan? Window { get; init; }

    /// <summary>
    /// Gets how long card payments are blocked for.
    /// </summary>
    public TimeSpan? BlockDuration { get; init; }

    /// <summary>
    /// Gets the checkout whose decline reached the limit.
    /// </summary>
    public string CheckoutSessionId { get; init; }

    /// <summary>
    /// Gets the payment provider of the declined payment.
    /// </summary>
    public string ProviderKey { get; init; }

    /// <summary>
    /// Gets the declined payment attempt whose decline reached the limit.
    /// </summary>
    public string AttemptId { get; init; }
}
