using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Invoicing.Services;

namespace CrestApps.OrchardCore.Agreements.Invoicing.Services;

/// <summary>
/// Groups billable items by the agreement their work was charged to, so each agreement's work is invoiced on its own; items
/// under no agreement are left to the default grouping.
/// </summary>
internal sealed class AgreementInvoiceGroupingPolicy : IInvoiceGroupingPolicy
{
    /// <inheritdoc/>
    public string Name => AgreementsConstants.RecordKind;

    /// <inheritdoc/>
    public string GroupKeyOf(BillableItem item)
        => string.IsNullOrEmpty(item?.AgreementId) ? null : AgreementsConstants.RecordKind + ":" + item.AgreementId;
}
