using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>
/// Describes an RMM task to CrestApps Recipes.
/// </summary>
internal abstract class RmmTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Integrations";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused", "NotFound"];

    protected static JsonSchemaBuilder Text(string description)
        => WorkflowActivitySchemaBuilders.String(description + " A plain string that supports Liquid.");
}
