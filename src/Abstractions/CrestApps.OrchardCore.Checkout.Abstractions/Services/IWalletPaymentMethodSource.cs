namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// A payment provider's own list of the cards a signed-in buyer saved with it at checkout, its wallet, apart from the
/// cards kept for charges made without the buyer (<see cref="ISavedPaymentMethodStore"/>). The buyer's account and the
/// self-service AI tools list both together (<see cref="AccountPaymentMethods"/>) and remove a wallet card through the
/// provider that holds it. A provider that keeps such cards, such as Stripe, implements it.
/// </summary>
/// <remarks>
/// Every call takes the owner, and only returns or removes that owner's cards, so an identifier sent from a browser or a
/// chat can never reach someone else's card. The card itself stays with the provider.
/// </remarks>
public interface IWalletPaymentMethodSource
{
    /// <summary>
    /// Gets the key of the provider that holds the cards, such as <c>stripe</c>.
    /// </summary>
    string ProviderKey { get; }

    /// <summary>
    /// Lists the user's saved cards, newest first.
    /// </summary>
    /// <param name="userId">The identifier of the user the cards belong to.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    Task<IReadOnlyList<WalletPaymentMethod>> ListAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes one of the user's saved cards from the provider. A card that isn't theirs is left alone.
    /// </summary>
    /// <param name="userId">The identifier of the user the card belongs to.</param>
    /// <param name="paymentMethodReference">The provider's reference of the card, from <see cref="WalletPaymentMethod.PaymentMethodReference"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Whether the card was the user's and was removed.</returns>
    Task<bool> RemoveAsync(string userId, string paymentMethodReference, CancellationToken cancellationToken = default);
}

/// <summary>
/// A card a buyer saved with a provider at checkout, as the provider describes it.
/// </summary>
public sealed class WalletPaymentMethod
{
    /// <summary>
    /// Gets or sets the provider's reference of the card. It is used to remove the card, and is never shown.
    /// </summary>
    public string PaymentMethodReference { get; set; }

    /// <summary>
    /// Gets or sets the card brand, for example <c>visa</c>.
    /// </summary>
    public string Brand { get; set; }

    /// <summary>
    /// Gets or sets the last four digits of the card.
    /// </summary>
    public string Last4 { get; set; }

    /// <summary>
    /// Gets or sets the expiration month.
    /// </summary>
    public int? ExpirationMonth { get; set; }

    /// <summary>
    /// Gets or sets the four-digit expiration year.
    /// </summary>
    public int? ExpirationYear { get; set; }
}
