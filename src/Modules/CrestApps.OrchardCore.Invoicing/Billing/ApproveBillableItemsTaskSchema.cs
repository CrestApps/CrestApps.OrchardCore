using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Invoicing.Billing;

internal sealed class ApproveBillableItemsTaskSchema : BillingReviewTaskSchema
{
    public override string Name => nameof(ApproveBillableItemsTask);

    protected override string DisplayText => "Approve Billable Items";

    protected override string Description => "Approves billable items for the next posting.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [("Items", Text("The billable items, by id, separated by commas."))];
}
