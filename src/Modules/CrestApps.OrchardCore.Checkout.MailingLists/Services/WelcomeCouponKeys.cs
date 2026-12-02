using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.SensitiveData;

namespace CrestApps.OrchardCore.Checkout.MailingLists.Services;

/// <summary>
/// Makes the idempotency key a welcome coupon is issued under: <c>mailing-list:{listId}:{keyed hash of the list and the
/// address's abuse key}</c>. It is the same for the aliases of one mailbox and survives unsubscribing and signing up
/// again (it never uses the member id), so each list gives an address one coupon, ever; the address itself is never in
/// the key. The hash is the tenant's <see cref="IKeyedHasher"/>, so another tenant's keys never match.
/// </summary>
internal static class WelcomeCouponKeys
{
    /// <summary>
    /// The text every key starts with.
    /// </summary>
    public const string Prefix = "mailing-list:";

    /// <summary>
    /// Returns the idempotency key of a list's welcome coupon for an address.
    /// </summary>
    /// <param name="hasher">The tenant's keyed hasher.</param>
    /// <param name="listId">The list's id.</param>
    /// <param name="email">The address, in any of its alias forms.</param>
    /// <param name="cancellationToken">The token that cancels the operation.</param>
    /// <returns>The key, or <see langword="null"/> when the address is empty.</returns>
    public static async Task<string> BuildAsync(IKeyedHasher hasher, string listId, string email, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hasher);
        ArgumentException.ThrowIfNullOrEmpty(listId);

        var abuseKey = EmailAddresses.AbuseKey(email);

        if (string.IsNullOrEmpty(abuseKey))
        {
            return null;
        }

        var hash = await hasher.HashAsync(CheckoutMailingListsConstants.WelcomeCouponHashPurpose, listId + "\n" + abuseKey, cancellationToken);

        return string.IsNullOrEmpty(hash) ? null : Prefix + listId + ":" + hash;
    }
}
