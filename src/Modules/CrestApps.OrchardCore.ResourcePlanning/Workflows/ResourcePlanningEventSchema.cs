using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

/// <summary>
/// Describes a Resource Planning event, which has no settings, to CrestApps Recipes.
/// </summary>
internal abstract class ResourcePlanningEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Resource Planning";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
