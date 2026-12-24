using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>FacebookLoginDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class FacebookLoginDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "FacebookLoginDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "Facebook login";

    /// <inheritdoc />
    protected override string Description => "Exports the Meta core settings as a 'FacebookCoreSettings' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
