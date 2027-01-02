using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Describes a billing review task to CrestApps Recipes.
/// </summary>
internal abstract class BillingReviewTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Invoicing";

    protected override IEnumerable<string> Outcomes => ["Done", "Failed"];

    protected static JsonSchemaBuilder Text(string description)
        => WorkflowActivitySchemaBuilders.String(description + " A plain string that supports Liquid.");
}
