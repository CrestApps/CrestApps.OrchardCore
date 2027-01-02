using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// The invoice grouping an account chooses, kept on the account.
/// </summary>
public sealed class AccountInvoicingPart : ContentPart
{
    /// <summary>
    /// Gets or sets the name of the account's invoice grouping policy, or <see langword="null"/> for the site's default.
    /// </summary>
    public string InvoiceGroupingPolicy { get; set; }
}
