using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// The input for <see cref="ICheckoutPaymentProvider.CancelAsync"/>. Cancellation releases or voids any
/// remote resource the provider created for an attempt that is being abandoned or compensated.
/// </summary>
public sealed class CancelPaymentContext
{
    /// <summary>
    /// The checkout session the payment belongs to.
    /// </summary>
    public CheckoutSession Session { get; set; }

    /// <summary>
    /// The durable attempt to cancel or compensate.
    /// </summary>
    public PaymentAttempt Attempt { get; set; }

    /// <summary>
    /// The reason the attempt is being canceled, recorded for audit.
    /// </summary>
    public string Reason { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether only a payment that took no money may be canceled. A provider then gives
    /// nothing back: when the payment was taken, is being processed, or can't be checked, it leaves it alone and answers
    /// <see cref="PaymentCancelResult.Pending"/>. It answers <see cref="PaymentCancelResult.Success"/> only once nobody can
    /// finish the payment any more, because the caller may then charge the same debt another way. Every provider must honor it.
    /// </summary>
    public bool VoidOnly { get; set; }
}
