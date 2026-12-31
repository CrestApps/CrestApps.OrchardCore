namespace CrestApps.OrchardCore.Checkout.Core.Models;

/// <summary>
/// Why a checkout failed, kept on the checkout so that whoever asks again is told the same.
/// </summary>
internal sealed class CheckoutFailure
{
    /// <summary>
    /// Gets or sets the reason, suitable for showing to the customer.
    /// </summary>
    public string Reason { get; set; }
}
