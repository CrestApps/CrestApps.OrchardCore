using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.ResourcePlanning.Deployments;

/// <summary>
/// Describes the capacity profiles deployment step.
/// </summary>
internal sealed class CapacityProfilesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(CapacityProfilesDeploymentStep);

    protected override string DisplayText => "Capacity profiles";

    protected override string Description => "Exports every capacity profile: each person's contract or shift pattern, holidays and utilization target.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
