using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// Describes an Assets event to CrestApps Recipes.
/// </summary>
internal abstract class AssetEventSchema : WorkflowActivitySchemaDefinitionBase
{
    protected override string Category => "Assets";

    protected override IEnumerable<string> Outcomes => ["Done"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
        => [];
}
