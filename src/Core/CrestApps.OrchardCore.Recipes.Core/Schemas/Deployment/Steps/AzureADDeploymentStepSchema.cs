using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>AzureADDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class AzureADDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "AzureADDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "Microsoft Entra ID";

    /// <inheritdoc />
    protected override string Description => "Exports the settings of the Microsoft Entra ID login.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
