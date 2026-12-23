using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>OpenIdValidationDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class OpenIdValidationDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "OpenIdValidationDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "OpenID validation";

    /// <inheritdoc />
    protected override string Description => "Exports the OpenID token validation settings.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
