using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Finds who is asked to pay a transaction another party than its buyer owes, such as an order placed for an account.
/// </summary>
public static class TransactionBillingContacts
{
    /// <summary>
    /// Gets the billing contacts of the transaction's payer: the users who manage its billing
    /// (<see cref="PartyAccess.Billing"/>), or, when it has none, the e-mail address of its billing profile.
    /// </summary>
    /// <param name="transaction">The transaction.</param>
    /// <param name="membership">The party membership service, or <see langword="null"/>.</param>
    /// <param name="billingProfiles">The billing profile service, or <see langword="null"/> when no module keeps billing profiles.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The contacts; none when the transaction's owner answers for paying it or the payer has no contact, so the owner is asked.</returns>
    public static async Task<IReadOnlyList<TransactionBillingContact>> GetAsync(
        Transaction transaction,
        IPartyMembershipService membership,
        IPartyBillingProfileService billingProfiles,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);

        if (transaction.IsOwnerThePayersContact())
        {
            return [];
        }

        var payer = transaction.GetPayer();

        if (membership is not null &&
            await membership.GetMemberUserIdsAsync(payer, PartyAccess.Billing, cancellationToken) is { Count: > 0 } userIds)
        {
            return [.. userIds.Select(userId => new TransactionBillingContact(CustomerOwner.ForUser(userId)))];
        }

        if (billingProfiles is not null &&
            await billingProfiles.GetAsync(payer, cancellationToken) is { Contact: { } contact } &&
            !string.IsNullOrWhiteSpace(contact.Email))
        {
            return [new TransactionBillingContact(CustomerOwner.ForGuest(payer.Id), new CustomerContact { DisplayName = contact.Name, Email = contact.Email })];
        }

        return [];
    }
}
