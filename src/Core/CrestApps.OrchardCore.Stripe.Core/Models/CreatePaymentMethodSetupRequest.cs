namespace CrestApps.OrchardCore.Stripe.Core.Models;

/// <summary>
/// Represents a request to keep a card on a Stripe customer without a payment, on Stripe's own page.
/// </summary>
public sealed class CreatePaymentMethodSetupRequest : StripeWriteRequest
{
    /// <summary>
    /// Gets or sets the Stripe customer the card is kept on.
    /// </summary>
    public string CustomerId { get; set; }

    /// <summary>
    /// Gets or sets the address Stripe sends the person to when the card is kept. Stripe replaces
    /// <c>{CHECKOUT_SESSION_ID}</c> in it with the identifier of the setup.
    /// </summary>
    public string SuccessUrl { get; set; }

    /// <summary>
    /// Gets or sets the address Stripe sends the person to when they go back without keeping a card.
    /// </summary>
    public string CancelUrl { get; set; }

    /// <summary>
    /// Gets or sets the metadata to store on the setup.
    /// </summary>
    public Dictionary<string, string> Metadata { get; set; }
}
