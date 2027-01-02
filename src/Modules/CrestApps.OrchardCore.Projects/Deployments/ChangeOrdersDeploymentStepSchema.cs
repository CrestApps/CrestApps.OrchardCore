using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Projects.Deployments;

/// <summary>
/// Describes the change orders deployment step.
/// </summary>
internal sealed class ChangeOrdersDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ChangeOrdersDeploymentStep);

    protected override string DisplayText => "Change orders";

    protected override string Description => "Exports every change order.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
