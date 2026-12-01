namespace CrestApps.OrchardCore.Checkout.Models;

/// <summary>
/// What the store does during a store-wide run of declined card payments.
/// </summary>
public enum DeclineSpikeAction
{
    /// <summary>
    /// Record a payment issue for the staff and keep taking payments.
    /// </summary>
    Notify,

    /// <summary>
    /// Guests must sign in to pay by card. Signed-in customers who have completed a checkout before pay as usual; newer
    /// accounts, which cost a card tester nothing, can't pay by card for now.
    /// </summary>
    RequireSignIn,

    /// <summary>
    /// Guests, and signed-in customers who have never completed a checkout, can't pay by card for now and are asked to use
    /// another way to pay; customers who have bought before pay as usual.
    /// </summary>
    PauseGuestCards,
}
