using CrestApps.OrchardCore.Invoicing.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>Starts when billing review changed billable items. Input: Action, ItemIds, Count.</summary>
public sealed class BillableItemsReviewedEvent(IStringLocalizer<BillableItemsReviewedEvent> stringLocalizer) : InvoiceEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(BillableItemsReviewedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Billable Items Reviewed"];
}
