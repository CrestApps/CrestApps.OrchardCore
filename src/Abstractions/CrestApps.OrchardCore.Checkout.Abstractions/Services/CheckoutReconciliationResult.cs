namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// The outcome of reconciling a checkout session's durable attempts against the payment providers'
/// authoritative APIs.
/// </summary>
public sealed class CheckoutReconciliationResult
{
    /// <summary>
    /// Whether every obligation on the session is settled by a verified, succeeded attempt.
    /// </summary>
    public bool IsFullySettled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the checkout has a payment attempt that was paid or can still be. One without
    /// was never begun, or only had payments that are over, which is a different situation from waiting on a provider.
    /// </summary>
    public bool HasAttempts { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether every obligation in <see cref="FailedObligationIds"/> failed before this
    /// check, in a payment the buyer made and was told about: nothing new went wrong, and the buyer can pay again.
    /// </summary>
    public bool HasOnlyEarlierDeclines { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a payment that is still open may be taken without the payer doing anything
    /// more, as far as its provider can tell.
    /// </summary>
    public bool HasPaymentUnderWay { get; set; }

    /// <summary>
    /// The obligation ids that are confirmed settled.
    /// </summary>
    public IList<string> SettledObligationIds { get; } = [];

    /// <summary>
    /// The obligation ids that are still outstanding (no verified successful attempt).
    /// </summary>
    public IList<string> OutstandingObligationIds { get; } = [];

    /// <summary>
    /// The obligation ids that were reported as failed by the provider.
    /// </summary>
    public IList<string> FailedObligationIds { get; } = [];
}
