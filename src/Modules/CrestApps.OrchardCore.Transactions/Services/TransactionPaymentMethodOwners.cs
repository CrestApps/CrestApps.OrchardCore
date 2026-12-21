using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Customers.Models;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Transactions.Services;

/// <summary>
/// Finds whose saved payment methods pay a transaction: its payer (<see cref="TransactionPayerExtensions.GetPayer"/>),
/// such as the account an invoice is billed to, then the parties <see cref="IPaymentMethodOwnerResolver"/> adds for it,
/// then the user who owns the transaction, as before payers were recorded.
/// </summary>
internal static class TransactionPaymentMethodOwners
{
    /// <summary>
    /// Gets the parties whose saved payment methods pay the transaction, in the order they are tried, each once.
    /// </summary>
    /// <param name="transaction">The transaction.</param>
    /// <param name="serviceProvider">The service provider the owner resolver is read from.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The parties; none when the transaction names nobody.</returns>
    public static async Task<IReadOnlyList<PartyRef>> GetAsync(Transaction transaction, IServiceProvider serviceProvider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(serviceProvider);

        var owners = new List<PartyRef>();
        var payer = transaction.GetPayer();

        if (!payer.IsEmpty)
        {
            var resolved = serviceProvider.GetService<IPaymentMethodOwnerResolver>() is { } resolver
                ? await resolver.GetOwnersAsync(payer, cancellationToken)
                : [payer];

            foreach (var owner in resolved)
            {
                if (!owner.IsEmpty && !owners.Contains(owner))
                {
                    owners.Add(owner);
                }
            }
        }

        // The user who owns the transaction paid it with their own cards before payers were recorded, so they still do.
        if (transaction.OwnerKind != CustomerOwnerKind.Guest && !string.IsNullOrEmpty(transaction.OwnerId))
        {
            var user = new PartyRef(PartyKinds.User, transaction.OwnerId);

            if (!owners.Contains(user))
            {
                owners.Add(user);
            }
        }

        return owners;
    }

    /// <summary>
    /// Gets the default payment method of the first party that keeps one that can be charged.
    /// </summary>
    /// <param name="store">The saved payment method store.</param>
    /// <param name="owners">The parties, in the order they are tried.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The payment method, or <see langword="null"/> when none of the parties keeps one.</returns>
    public static async Task<CustomerPaymentMethod> GetDefaultAsync(ISavedPaymentMethodStore store, IReadOnlyList<PartyRef> owners, CancellationToken cancellationToken)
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
}
