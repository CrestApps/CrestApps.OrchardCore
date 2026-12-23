using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>AllMediaProfilesDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class AllMediaProfilesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "AllMediaProfilesDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "All media profiles";

    /// <inheritdoc />
    protected override string Description => "Exports every media profile as a 'MediaProfiles' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
