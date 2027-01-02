using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>
/// Describes a Resource Planning task to CrestApps Recipes.
/// </summary>
internal abstract class ResourcePlanningTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Resource Planning";

    protected override IEnumerable<string> Outcomes => ["Done", "Refused", "NotFound"];

    protected static JsonSchemaBuilder Text(string description)
        => WorkflowActivitySchemaBuilders.String(description + " A plain string that supports Liquid.");
}
