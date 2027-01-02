using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Integrations.Rmm.Workflows;

/// <summary>
/// Describes an RMM event, which has no settings, to CrestApps Recipes.
/// </summary>
internal abstract class RmmEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Integrations";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
