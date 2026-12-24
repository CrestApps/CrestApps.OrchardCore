using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Parties.Services;
using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// Finds whose saved payment methods pay a transaction, for every module that charges one without anyone present: its
/// payer (<see cref="TransactionPayerExtensions.GetPayer"/>), such as the account an invoice is billed to, then the
/// parties <see cref="IPaymentMethodOwnerResolver"/> adds for it, such as the user a customer record belongs to.
/// </summary>
/// <remarks>
/// The user who owns a transaction is not a payer by that alone: the buyer who ordered for their account owns the order's
/// debt, but the account owes it, and the buyer's own cards never pay it. They do when the transaction names no payer, or
/// names them.
/// </remarks>
public static class TransactionPaymentMethodOwners
{
    /// <summary>
    /// Gets the parties whose saved payment methods pay the transaction, in the order they are tried, each once.
    /// </summary>
    /// <param name="transaction">The transaction.</param>
    /// <param name="resolver">The resolver that adds the parties paying for the payer, or <see langword="null"/> for the payer alone.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The parties; none when the transaction names nobody.</returns>
    public static async Task<IReadOnlyList<PartyRef>> GetAsync(Transaction transaction, IPaymentMethodOwnerResolver resolver, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);

        var payer = transaction.GetPayer();

        if (payer.IsEmpty)
        {
            return [];
        }

        if (string.Equals(payer.Kind, PartyKinds.User, StringComparison.OrdinalIgnoreCase))
        {
            // Saved payment methods are kept under the kind as the platform writes it.
            payer = new PartyRef(PartyKinds.User, payer.Id);
        }

        if (resolver is null)
        {
            return [payer];
        }

        return [.. (await resolver.GetOwnersAsync(payer, cancellationToken) ?? []).Where(owner => !owner.IsEmpty).Distinct()];
    }

    /// <summary>
    /// Gets whether the user who owns a transaction pays it themselves, with their own payment methods: it names no payer,
    /// or its payer, or a party that pays for the payer, is that user. The buyer who placed an order an account owes doesn't.
    /// </summary>
    /// <param name="transaction">The transaction.</param>
    /// <param name="resolver">The resolver that adds the parties paying for the payer, or <see langword="null"/> for the payer alone.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when its owner pays it.</returns>
    public static async Task<bool> IsPaidByItsOwnerAsync(Transaction transaction, IPaymentMethodOwnerResolver resolver, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);

        return transaction.GetPayer().IsEmpty ||
            (!string.IsNullOrEmpty(transaction.OwnerId) &&
                (await GetAsync(transaction, resolver, cancellationToken)).Contains(new PartyRef(PartyKinds.User, transaction.OwnerId)));
    }

    /// <summary>
    /// Gets the default payment method of the first party that keeps one that can be charged.
    /// </summary>
    /// <param name="store">The saved payment method store.</param>
    /// <param name="owners">The parties, in the order they are tried.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The payment method, or <see langword="null"/> when none of the parties keeps one.</returns>
    public static async Task<CustomerPaymentMethod> GetDefaultAsync(ISavedPaymentMethodStore store, IReadOnlyList<PartyRef> owners, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(store);

        foreach (var owner in owners ?? [])
        {
            if (await store.GetDefaultAsync(owner, cancellationToken) is { } method)
            {
                return method;
            }
        }

        return null;
    }

    /// <summary>
    /// Gets whether a saved payment method belongs to one of the parties.
    /// </summary>
    /// <param name="method">The payment method.</param>
    /// <param name="owners">The parties.</param>
    /// <returns><see langword="true"/> when one of the parties owns it.</returns>
    public static bool IsOwnedByAny(CustomerPaymentMethod method, IReadOnlyList<PartyRef> owners)
        => method is not null && !method.Owner.IsEmpty && (owners ?? []).Contains(method.Owner);

    /// <summary>
    /// Gets whether a person may be told which payment method pays a transaction, such as in a notice or an export of
    /// their data. A payment method the buyer's own checkout kept is the buyer's, so only they are told. Any other is named
    /// to whoever owns it, to an owner who answers for paying the transaction, and, when the payer or a party paying for it
    /// owns it, to those who manage the payer's billing (<see cref="PartyAccess.Billing"/>). The buyer who ordered for an
    /// account isn't told the account's.
    /// </summary>
    /// <param name="transaction">The transaction.</param>
    /// <param name="method">The payment method when it is known, or <see langword="null"/>.</param>
    /// <param name="person">The person.</param>
    /// <param name="membership">The party membership service, or <see langword="null"/> when nobody manages another party's billing.</param>
    /// <param name="resolver">The resolver that adds the parties paying for the payer, or <see langword="null"/> for the payer alone.</param>
    /// <param name="keptAtCheckout">Whether it is the payment method the buyer's own checkout kept.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when the payment method may be named to them.</returns>
    public static async Task<bool> MayBeNamedToAsync(
        Transaction transaction,
        CustomerPaymentMethod method,
        CustomerOwner person,
        IPartyMembershipService membership,
        IPaymentMethodOwnerResolver resolver,
        bool keptAtCheckout,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(transaction);

        if (person is null)
        {
            return false;
        }

        var isOwner = !string.IsNullOrEmpty(transaction.OwnerId) && person.Equals(transaction.GetOwner());

        if (keptAtCheckout)
        {
            return isOwner;
        }

        var isUser = person.Kind == CustomerOwnerKind.Authenticated;
        var party = new PartyRef(isUser ? PartyKinds.User : PartyKinds.Guest, person.Id);

        if (method?.Owner == party || (isOwner && transaction.IsOwnerThePayersContact()))
        {
            return true;
        }

        return isUser &&
            membership is not null &&
            IsOwnedByAny(method, await GetAsync(transaction, resolver, cancellationToken)) &&
            await membership.IsMemberAsync(transaction.GetPayer(), person.Id, PartyAccess.Billing, cancellationToken);
    }
}
