using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>OpenIdServerDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class OpenIdServerDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "OpenIdServerDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "OpenID server";

    /// <inheritdoc />
    protected override string Description => "Exports the OpenID server settings as an 'OpenIdServerSettings' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
