namespace CrestApps.OrchardCore.Checkout;

/// <summary>
/// The settled state of a single payment transaction recorded against a checkout.
/// </summary>
public enum PaymentStatus
{
    /// <summary>
    /// The outcome of the payment is not yet known.
    /// </summary>
    Unknown,

    /// <summary>
    /// The payment was confirmed by the provider.
    /// </summary>
    Succeeded,

    /// <summary>
    /// The payment failed at the provider.
    /// </summary>
    Failed,

    /// <summary>
    /// The provider accepted the payment and is settling it, which can take days, such as a bank debit. It may still fail,
    /// so nothing is paid yet, and nothing else may be charged for the same debt meanwhile.
    /// </summary>
    Processing,
}
