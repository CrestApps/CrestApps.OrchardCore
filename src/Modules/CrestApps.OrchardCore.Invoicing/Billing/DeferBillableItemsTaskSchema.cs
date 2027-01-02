using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Invoicing.Billing;

internal sealed class DeferBillableItemsTaskSchema : BillingReviewTaskSchema
{
    public override string Name => nameof(DeferBillableItemsTask);

    protected override string DisplayText => "Defer Billable Items";

    protected override string Description => "Leaves billable items for a later bill, until a day or until they are reopened.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [("Items", Text("The billable items, by id, separated by commas.")), ("Until", Text("The day they come back, yyyy-MM-dd.")), ("Reason", Text("Why."))];
}
