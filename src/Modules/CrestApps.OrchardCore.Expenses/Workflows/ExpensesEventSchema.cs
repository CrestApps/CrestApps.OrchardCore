using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Expenses.Workflows;

/// <summary>
/// Describes an Expenses event, which has no settings, to CrestApps Recipes.
/// </summary>
internal abstract class ExpensesEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Expenses";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
