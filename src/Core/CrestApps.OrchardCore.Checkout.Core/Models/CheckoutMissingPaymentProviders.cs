namespace CrestApps.OrchardCore.Checkout.Core.Models;

/// <summary>
/// When each open payment attempt of a checkout first found its provider missing (turned off or uninstalled), kept on the
/// checkout so the time a checkout waits for that provider to come back is counted from then, not from when the payment
/// was begun.
/// </summary>
internal sealed class CheckoutMissingPaymentProviders
{
    /// <summary>
    /// Gets or sets the time each attempt, by its id, first found its provider missing.
    /// </summary>
    public Dictionary<string, DateTime> SinceUtc { get; set; } = [];
}
