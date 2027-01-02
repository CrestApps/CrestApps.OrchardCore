using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>
/// Describes an Expenses task to CrestApps Recipes.
/// </summary>
internal abstract class ExpensesTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Expenses";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused", "NotFound"];

    protected static JsonSchemaBuilder Text(string description)
        => WorkflowActivitySchemaBuilders.String(description + " A plain string that supports Liquid.");
}
