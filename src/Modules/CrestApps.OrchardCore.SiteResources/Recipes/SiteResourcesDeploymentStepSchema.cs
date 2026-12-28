using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using CrestApps.OrchardCore.SiteResources.Deployments;
using Json.Schema;

namespace CrestApps.OrchardCore.SiteResources.Recipes;

/// <summary>
/// Describes the site resources deployment step to CrestApps Recipes.
/// </summary>
internal sealed class SiteResourcesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(SiteResourcesDeploymentStep);

    protected override string DisplayText => "Site resources";

    protected override string Description => "Exports all the site's stylesheets and scripts.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
