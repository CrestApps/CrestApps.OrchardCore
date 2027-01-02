using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.ResourcePlanning.Deployments;

/// <summary>
/// Describes the allocations deployment step.
/// </summary>
internal sealed class AllocationsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(AllocationsDeploymentStep);

    protected override string DisplayText => "Allocations";

    protected override string Description => "Exports every allocation: the hours booked of each person or work role for a piece of work, tentative or confirmed, released ones included.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
