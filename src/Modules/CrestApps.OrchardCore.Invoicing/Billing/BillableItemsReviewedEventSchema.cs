using CrestApps.OrchardCore.Invoicing.Recipes.Workflows;

namespace CrestApps.OrchardCore.Invoicing.Billing;

internal sealed class BillableItemsReviewedEventSchema : InvoiceEventSchemaBase
{
    public override string Name => nameof(BillableItemsReviewedEvent);

    protected override string DisplayText => "Billable Items Reviewed";

    protected override string Description => "Starts when billing review approves, adjusts, defers, reopens, reverses or takes billable items off the bill. Input: Action, ItemIds and Count.";
}
