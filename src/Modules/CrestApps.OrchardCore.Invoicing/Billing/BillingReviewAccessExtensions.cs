using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Applies a billing review scope.
/// </summary>
public static class BillingReviewAccessExtensions
{
    /// <summary>
    /// Gets whether a billable item is billed to an account in the scope.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="item">The item.</param>
    /// <returns><see langword="true"/> when the scope holds the item.</returns>
    public static bool Includes(this AccountScope scope, BillableItem item)
        => scope is not null
            && item is not null
            && (scope.All || (item.Party is { Kind: PartyKinds.Account } party && scope.Includes(party.Id)));

    /// <summary>
    /// Gets the accounts of a scope limited to some accounts, to narrow a <see cref="BillingReviewQuery"/>.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The account ids, or <see langword="null"/> for every customer.</returns>
    public static IReadOnlyCollection<string> AccountIdsOrAll(this AccountScope scope)
        => scope.All ? null : [.. scope.AccountIds];
}
