using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;

namespace CrestApps.OrchardCore.Invoicing.Core.Services;

/// <summary>
/// The built-in <c>Subject</c> grouping policy: the items of each subject, such as a ticket or a work order, on an
/// invoice of their own.
/// </summary>
public sealed class SubjectInvoiceGroupingPolicy : IInvoiceGroupingPolicy
{
    /// <inheritdoc/>
    public string Name => InvoicingConstants.BillingReview.SubjectPolicy;

    /// <inheritdoc/>
    public string GroupKeyOf(BillableItem item)
        => item is null || item.Subject.IsEmpty ? null : item.Subject.ToString();
}
