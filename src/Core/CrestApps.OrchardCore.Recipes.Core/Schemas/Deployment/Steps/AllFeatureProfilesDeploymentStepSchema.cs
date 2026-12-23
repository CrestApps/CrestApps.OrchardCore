using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>AllFeatureProfilesDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class AllFeatureProfilesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "AllFeatureProfilesDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "All feature profiles";

    /// <inheritdoc />
    protected override string Description => "Exports every tenant feature profile as a 'FeatureProfiles' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
