using CrestApps.OrchardCore.Invoicing.Recipes.Workflows;

namespace CrestApps.OrchardCore.Invoicing.Billing;

internal sealed class BillingPostedEventSchema : InvoiceEventSchemaBase
{
    public override string Name => nameof(BillingPostedEvent);

    protected override string DisplayText => "Billing Posted";

    protected override string Description => "Starts when billing review posts approved items onto draft invoices. Input: InvoiceIds, ItemIds and Count.";
}
