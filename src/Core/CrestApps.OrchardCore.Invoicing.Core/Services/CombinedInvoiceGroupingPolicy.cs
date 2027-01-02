using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The built-in <c>Combined</c> grouping policy: all of a customer's items in a currency on one invoice.
/// </summary>
public sealed class CombinedInvoiceGroupingPolicy : IInvoiceGroupingPolicy
{
    /// <inheritdoc/>
    public string Name => InvoicingConstants.BillingReview.CombinedPolicy;

    /// <inheritdoc/>
    public string GroupKeyOf(BillableItem item)
        => null;
}
