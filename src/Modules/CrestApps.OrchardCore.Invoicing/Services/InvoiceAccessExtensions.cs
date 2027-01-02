using CrestApps.OrchardCore.Accounts.Services;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Parties.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// Applies an invoice scope.
/// </summary>
public static class InvoiceAccessExtensions
{
    /// <summary>
    /// Gets whether an invoice is billed to an account in the scope.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="invoice">The invoice.</param>
    /// <returns><see langword="true"/> when the scope holds the invoice.</returns>
    public static bool Includes(this AccountScope scope, Invoice invoice)
        => scope is not null
            && invoice is not null
            && (scope.All || (invoice.BillTo?.Party is { Kind: PartyKinds.Account } party && scope.Includes(party.Id)));

    /// <summary>
    /// Gets the bill-to parties of a scope limited to some accounts, to narrow an <see cref="InvoiceQuery"/>.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <returns>The parties, or <see langword="null"/> for every invoice.</returns>
    public static IList<PartyRef> BillToParties(this AccountScope scope)
        => scope.All ? null : [.. scope.AccountIds.Select(id => new PartyRef(PartyKinds.Account, id))];
}
