using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.ThemeDesigner.Deployments;
using Json.Schema;

namespace CrestApps.OrchardCore.ThemeDesigner.Recipes;

/// <summary>
/// Describes the appearance profiles deployment step to CrestApps Recipes.
/// </summary>
internal sealed class AppearanceProfilesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(AppearanceProfilesDeploymentStep);

    protected override string DisplayText => "Appearance profiles";

    protected override string Description => "Exports all the appearance profiles of the site, as they are now, with the layers their widgets are in.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
    {
        yield return (nameof(AppearanceProfilesDeploymentStep.PublishOnImport), new JsonSchemaBuilder()
            .Type(SchemaValueType.Boolean)
            .Description("Whether the site that receives them also publishes the profile that is published here, which is then exported as visitors see it, without its unpublished changes."));
    }
}
