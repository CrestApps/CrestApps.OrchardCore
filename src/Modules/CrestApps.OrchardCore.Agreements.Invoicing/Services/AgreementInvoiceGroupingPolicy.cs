using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Groups billable items by the agreement they were done under, such as rebilled expenses, so the work of each agreement is
/// invoiced on its own; items of no agreement are left to the default grouping. What the agreement itself bills has
/// invoices of its own.
/// </summary>
internal sealed class AgreementInvoiceGroupingPolicy : IInvoiceGroupingPolicy
{
    /// <inheritdoc/>
    public string Name => AgreementsConstants.RecordKind;

    /// <inheritdoc/>
    public string GroupKeyOf(BillableItem item)
        => string.IsNullOrEmpty(item?.AgreementId) ? null : AgreementsConstants.RecordKind + ":" + item.AgreementId;
}
