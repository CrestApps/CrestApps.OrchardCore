using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>PlacementsDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class PlacementsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "PlacementsDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "Placements";

    /// <inheritdoc />
    protected override string Description => "Exports every placement as a 'Placements' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
