using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>MicrosoftAccountDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class MicrosoftAccountDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "MicrosoftAccountDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "Microsoft account";

    /// <inheritdoc />
    protected override string Description => "Exports the settings of the Microsoft account login.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
