namespace CrestApps.OrchardCore.Stripe.Core.Models;

/// <summary>
/// Represents the state of a setup that keeps a card without a payment, as Stripe reports it.
/// </summary>
public sealed class PaymentMethodSetupDetails
{
    /// <summary>
    /// Gets or sets the identifier of the setup, a Stripe Checkout Session.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets whether the person finished at Stripe's page and the card can be charged later without them.
    /// </summary>
    public bool IsComplete { get; set; }

    /// <summary>
    /// Gets or sets the Stripe customer the card is kept on.
    /// </summary>
    public string CustomerId { get; set; }

    /// <summary>
    /// Gets or sets the Stripe payment method kept.
    /// </summary>
    public string PaymentMethodId { get; set; }

    /// <summary>
    /// Gets or sets whether the card is kept in Stripe's live mode. It can only be charged in the mode it is kept in.
    /// </summary>
    public bool LiveMode { get; set; }

    /// <summary>
    /// Gets or sets the metadata stored on the setup when it was created.
    /// </summary>
    public Dictionary<string, string> Metadata { get; set; }
}
