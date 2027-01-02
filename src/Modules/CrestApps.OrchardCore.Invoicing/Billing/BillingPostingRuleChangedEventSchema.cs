using CrestApps.OrchardCore.Invoicing.Recipes.Workflows;

namespace CrestApps.OrchardCore.Invoicing.Billing;

internal sealed class BillingPostingRuleChangedEventSchema : InvoiceEventSchemaBase
{
    public override string Name => nameof(BillingPostingRuleChangedEvent);

    protected override string DisplayText => "Billing Posting Rule Changed";

    protected override string Description => "Starts when a billing posting rule is created, changed or deleted. Input: RuleId, Name, SourceType, Enabled and Change.";
}
