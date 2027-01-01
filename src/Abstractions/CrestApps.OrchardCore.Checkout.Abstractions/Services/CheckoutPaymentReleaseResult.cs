namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// What became of the payments begun for a checkout that is about to be edited.
/// </summary>
public enum CheckoutPaymentReleaseResult
{
    /// <summary>
    /// No payment is live any more: the edit may go ahead.
    /// </summary>
    Released,

    /// <summary>
    /// A payment was taken already, or the provider would not cancel it: the edit must wait.
    /// </summary>
    PaymentInProgress,

    /// <summary>
    /// A payment was begun with a provider that isn't there any more (it was turned off or uninstalled), so it can be
    /// neither checked nor canceled and may still take the money: the edit must wait until the provider is back.
    /// </summary>
    ProviderUnavailable,
}
