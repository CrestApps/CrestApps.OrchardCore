using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.TenantHierarchy.Deployments;

/// <summary>
/// Describes the child tenant plans deployment step to CrestApps Recipes.
/// </summary>
internal sealed class ChildPlansDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ChildPlansDeploymentStep);

    protected override string DisplayText => "Child tenant plans";

    protected override string Description => "Exports the feature profiles and limits of child tenants. Plans that another module keeps up to date are left out.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
    {
        yield break;
    }
}
