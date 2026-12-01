namespace CrestApps.OrchardCore.Checkout.AuditTrail;

/// <summary>
/// What a "Card payments blocked" event records. It never holds a raw address: a network is masked to its /24, and an
/// IPv6 network is its /64.
/// </summary>
public sealed class CardPaymentsBlockedAuditData
{
    /// <summary>
    /// Gets or sets the attempt policy whose limit was reached, such as <c>payment-decline-network</c>.
    /// </summary>
    public string Policy { get; set; }

    /// <summary>
    /// Gets or sets who was blocked: a masked network, a customer's user id, an IPv6 site, an agent platform, or the store.
    /// </summary>
    public string Blocked { get; set; }

    /// <summary>
    /// Gets or sets the declines that reached the limit.
    /// </summary>
    public int? Declines { get; set; }

    /// <summary>
    /// Gets or sets the window the declines were counted in.
    /// </summary>
    public TimeSpan? Window { get; set; }

    /// <summary>
    /// Gets or sets how long card payments are blocked for.
    /// </summary>
    public TimeSpan? BlockDuration { get; set; }

    /// <summary>
    /// Gets or sets the checkout whose decline reached the limit.
    /// </summary>
    public string CheckoutSessionId { get; set; }

    /// <summary>
    /// Gets or sets the payment provider of the declined payment.
    /// </summary>
    public string ProviderKey { get; set; }
}
