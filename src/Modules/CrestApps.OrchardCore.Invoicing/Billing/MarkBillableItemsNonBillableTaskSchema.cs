using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Invoicing.Billing;

internal sealed class MarkBillableItemsNonBillableTaskSchema : BillingReviewTaskSchema
{
    public override string Name => nameof(MarkBillableItemsNonBillableTask);

    protected override string DisplayText => "Mark Billable Items Non-Billable";

    protected override string Description => "Takes billable items off the bill, with the reason.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [("Items", Text("The billable items, by id, separated by commas.")), ("Reason", Text("Why."))];
}
