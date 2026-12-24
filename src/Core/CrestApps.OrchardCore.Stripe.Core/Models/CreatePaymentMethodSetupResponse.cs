namespace CrestApps.OrchardCore.Stripe.Core.Models;

/// <summary>
/// Represents a setup Stripe created to keep a card without a payment.
/// </summary>
public sealed class CreatePaymentMethodSetupResponse
{
    /// <summary>
    /// Gets or sets the identifier of the setup, a Stripe Checkout Session.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets the address of Stripe's page where the card is typed.
    /// </summary>
    public string Url { get; set; }
}
