using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>AllLayersDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class AllLayersDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "AllLayersDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "All layers";

    /// <inheritdoc />
    protected override string Description => "Exports every layer as a 'Layers' recipe step, and the layer settings as a 'Settings' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
