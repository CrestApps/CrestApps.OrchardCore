using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.TenantHierarchy.Deployments;

/// <summary>
/// Describes the child tenant owners deployment step to CrestApps Recipes.
/// </summary>
internal sealed class ChildOwnersDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ChildOwnersDeploymentStep);

    protected override string DisplayText => "Child tenant owners";

    protected override string Description => "Exports the records child tenants belong to, so another copy of this site links them the same way.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
    {
        yield break;
    }
}
