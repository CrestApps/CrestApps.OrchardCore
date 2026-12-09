using System.Security.Cryptography;
using System.Text;
using CrestApps.OrchardCore.Checkout.Models;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// Every card a signed-in buyer saved, as their account's payment methods page lists them: the cards kept for charges
/// made without them (<see cref="ISavedPaymentMethodStore"/>), the default first, and the cards they saved with a
/// provider at checkout (<see cref="IWalletPaymentMethodSource"/>) that aren't kept already. A card is described by its
/// brand, last four digits and expiry only: no provider reference ever leaves here, and a wallet card is named by an id
/// made from its reference that only finds it again among the same buyer's cards.
/// </summary>
public static class AccountPaymentMethods
{
    /// <summary>
    /// The kind of a card kept for charges made without the buyer, which can be their default.
    /// </summary>
    public const string KeptKind = "kept";

    /// <summary>
    /// The kind of a card saved with a provider at checkout.
    /// </summary>
    public const string WalletKind = "wallet";

    /// <summary>
    /// Returns the provider references of the kept cards, so a wallet card listed with them isn't listed twice.
    /// </summary>
    /// <param name="kept">The kept cards.</param>
    public static HashSet<string> KeptReferences(IEnumerable<CustomerPaymentMethod> kept)
        => (kept ?? [])
            .Select(method => method.PaymentMethod?.PaymentMethodReference)
            .Where(reference => !string.IsNullOrEmpty(reference))
            .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Lists every card the user saved: the kept cards first, the default first, then the wallet cards of each provider
    /// that aren't kept already.
    /// </summary>
    /// <param name="keptStore">The kept cards, or <see langword="null"/> when the checkout keeps none.</param>
    /// <param name="wallets">The providers' wallets.</param>
    /// <param name="userId">The user the cards belong to.</param>
    /// <param name="utcNow">The current time, to tell an expired card.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    public static async Task<IReadOnlyList<AccountPaymentMethod>> ListAsync(
        ISavedPaymentMethodStore keptStore,
        IEnumerable<IWalletPaymentMethodSource> wallets,
        string userId,
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var result = new List<AccountPaymentMethod>();

        if (string.IsNullOrEmpty(userId))
        {
            return result;
        }

        IReadOnlyList<CustomerPaymentMethod> kept = keptStore is null ? [] : await keptStore.ListAsync(userId, cancellationToken);

        foreach (var method in kept)
        {
            result.Add(new AccountPaymentMethod
            {
                Id = method.ItemId,
                Kind = KeptKind,
                ProviderKey = method.PaymentMethod?.ProviderKey,
                Brand = method.PaymentMethod?.Brand,
                Last4 = method.PaymentMethod?.Last4,
                ExpirationMonth = method.PaymentMethod?.ExpirationMonth,
                ExpirationYear = method.PaymentMethod?.ExpirationYear,
                IsDefault = method.IsDefault,
                IsExpired = method.PaymentMethod?.IsExpired(utcNow) == true,
                LastChargedUtc = method.LastChargedUtc,
            });
        }

        var keptReferences = KeptReferences(kept);

        foreach (var wallet in wallets ?? [])
        {
            foreach (var card in await wallet.ListAsync(userId, cancellationToken))
            {
                if (string.IsNullOrEmpty(card?.PaymentMethodReference) || keptReferences.Contains(card.PaymentMethodReference))
                {
                    continue;
                }

                result.Add(new AccountPaymentMethod
                {
                    Id = WalletId(wallet.ProviderKey, card.PaymentMethodReference),
                    Kind = WalletKind,
                    ProviderKey = wallet.ProviderKey,
                    Brand = card.Brand,
                    Last4 = card.Last4,
                    ExpirationMonth = card.ExpirationMonth,
                    ExpirationYear = card.ExpirationYear,
                    IsExpired = new SavedPaymentMethod { ExpirationMonth = card.ExpirationMonth, ExpirationYear = card.ExpirationYear }.IsExpired(utcNow),
                });
            }
        }

        return result;
    }

    /// <summary>
    /// Removes one of the user's cards by the id <see cref="ListAsync"/> gave it: a kept card is no longer charged for new
    /// automatic payments, and a wallet card is removed from the provider.
    /// </summary>
    /// <param name="keptStore">The kept cards, or <see langword="null"/> when the checkout keeps none.</param>
    /// <param name="wallets">The providers' wallets.</param>
    /// <param name="userId">The user the card belongs to.</param>
    /// <param name="id">The card's id, from <see cref="ListAsync"/>.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The kind of card removed, or <see langword="null"/> when the user has none with that id.</returns>
    public static async Task<string> RemoveAsync(
        ISavedPaymentMethodStore keptStore,
        IEnumerable<IWalletPaymentMethodSource> wallets,
        string userId,
        string id,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId) || string.IsNullOrEmpty(id))
        {
            return null;
        }

        if (keptStore is not null && await keptStore.RemoveAsync(userId, id, cancellationToken))
        {
            return KeptKind;
        }

        foreach (var wallet in wallets ?? [])
        {
            if (!id.StartsWith(wallet.ProviderKey + ":", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var card in await wallet.ListAsync(userId, cancellationToken))
            {
                if (!string.IsNullOrEmpty(card?.PaymentMethodReference) &&
                    string.Equals(WalletId(wallet.ProviderKey, card.PaymentMethodReference), id, StringComparison.Ordinal))
                {
                    return await wallet.RemoveAsync(userId, card.PaymentMethodReference, cancellationToken) ? WalletKind : null;
                }
            }
        }

        return null;
    }

    // A wallet card's id: the provider and a digest of its reference, so the reference itself is never shown.
    private static string WalletId(string providerKey, string reference)
        => $"{providerKey}:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(reference)))[..16]}";
}

/// <summary>
/// One card a buyer saved, as their account lists it.
/// </summary>
public sealed class AccountPaymentMethod
{
    /// <summary>
    /// Gets the card's id, to make it the default or remove it.
    /// </summary>
    public string Id { get; init; }

    /// <summary>
    /// Gets the kind of card: <see cref="AccountPaymentMethods.KeptKind"/> or <see cref="AccountPaymentMethods.WalletKind"/>.
    /// </summary>
    public string Kind { get; init; }

    /// <summary>
    /// Gets the key of the provider that holds the card.
    /// </summary>
    public string ProviderKey { get; init; }

    /// <summary>
    /// Gets the card brand, for example <c>visa</c>.
    /// </summary>
    public string Brand { get; init; }

    /// <summary>
    /// Gets the last four digits of the card.
    /// </summary>
    public string Last4 { get; init; }

    /// <summary>
    /// Gets the expiration month.
    /// </summary>
    public int? ExpirationMonth { get; init; }

    /// <summary>
    /// Gets the four-digit expiration year.
    /// </summary>
    public int? ExpirationYear { get; init; }

    /// <summary>
    /// Gets whether this is the buyer's default card for automatic payments. Only a kept card can be.
    /// </summary>
    public bool IsDefault { get; init; }

    /// <summary>
    /// Gets whether the card has expired.
    /// </summary>
    public bool IsExpired { get; init; }

    /// <summary>
    /// Gets when a kept card was last charged without the buyer present.
    /// </summary>
    public DateTime? LastChargedUtc { get; init; }
}
