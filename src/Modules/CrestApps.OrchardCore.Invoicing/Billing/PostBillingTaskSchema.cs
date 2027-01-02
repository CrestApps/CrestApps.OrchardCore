using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Invoicing.Billing;

internal sealed class PostBillingTaskSchema : BillingReviewTaskSchema
{
    public override string Name => nameof(PostBillingTask);

    protected override string DisplayText => "Post Billing";

    protected override string Description => "Posts the approved billable items up to a cut-off day onto draft invoices.";

    protected override IEnumerable<string> Outcomes => ["Done", "Busy", "Failed"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [("CutOffDate", Text("The cut-off day, yyyy-MM-dd.")), ("Party", Text("The only customer to post, as Kind:Id; empty for every customer."))];
}
