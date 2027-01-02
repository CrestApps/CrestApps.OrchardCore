using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// Describes <see cref="AssignSoftwareLicenseTask"/> to CrestApps Recipes.
/// </summary>
internal sealed class AssignSoftwareLicenseTaskSchema : WorkflowActivitySchemaDefinitionBase
{
    public override string Name => nameof(AssignSoftwareLicenseTask);

    protected override string DisplayText => "Assign Software License";

    protected override string Description => "Installs a software license on an asset, or removes it, within the license's seats.";

    protected override string Category => "Assets";

    protected override IEnumerable<string> Outcomes => ["Done", "NotFound", "Refused"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("LicenseId", WorkflowActivitySchemaBuilders.String("The license's id. A plain string that supports Liquid."));
        yield return ("AssetId", WorkflowActivitySchemaBuilders.String("The asset's id. A plain string that supports Liquid."));
        yield return ("Remove", new JsonSchemaBuilder().Type(SchemaValueType.Boolean).Description("Whether the license is removed from the asset instead."));
    }
}
