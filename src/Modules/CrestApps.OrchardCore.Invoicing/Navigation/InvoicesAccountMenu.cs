using CrestApps.OrchardCore.Commerce;
using CrestApps.OrchardCore.Invoicing.Core;
using Microsoft.Extensions.Localization;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Invoicing.Navigation;

/// <summary>
/// Adds Invoices to the customer's account menu, in place of the ledger's "Balances and invoices": the invoices the
/// ledger lists are these invoices, so the account keeps one entry for them, and the Invoices page links to the ledger's
/// statement for the balance and receipts.
/// </summary>
/// <remarks>
/// The Invoicing feature depends on Transactions, so Orchard Core runs this provider after the ledger's and the ledger's
/// item is already in the builder.
/// </remarks>
public sealed class InvoicesAccountMenu : NamedNavigationProvider
{
    /// <summary>
    /// The id of the ledger's "Balances and invoices" item (Transactions), which Invoices replaces.
    /// </summary>
    public const string StatementItemId = "account-transactions";

    internal readonly IStringLocalizer S;

    public InvoicesAccountMenu(IStringLocalizer<InvoicesAccountMenu> stringLocalizer)
        : base(CommerceConstants.Account.MenuName)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder.Remove(item => string.Equals(item.Id, StatementItemId, StringComparison.Ordinal));

        builder.Add(S["Invoices"], "39", invoices => invoices
            .Id("account-invoices")
            .AddClass("fa-solid fa-file-invoice")
            .Url("~/my-invoices")
            .Permission(InvoicingPermissions.ViewOwnInvoices));

        return ValueTask.CompletedTask;
    }
}
