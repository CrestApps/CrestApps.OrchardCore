namespace CrestApps.OrchardCore.Stripe.Models;

/// <summary>
/// The Stripe customer that holds the cards of a party that isn't a user, such as an account, in one of Stripe's modes. It
/// is kept on its own, not only with the cards, so the party keeps the same customer after every card was removed. A user's
/// customer is kept on the user.
/// </summary>
public sealed class StripePartyCustomer
{
    /// <summary>
    /// Gets or sets the kind of party.
    /// </summary>
    public string OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the party.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets whether the customer is in Stripe's live mode; Stripe keeps the customers of each mode apart.
    /// </summary>
    public bool IsLive { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the customer at Stripe.
    /// </summary>
    public string CustomerId { get; set; }
}
