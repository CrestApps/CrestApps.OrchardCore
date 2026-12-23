using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>ThemesDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class ThemesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "ThemesDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "Themes";

    /// <inheritdoc />
    protected override string Description => "Exports the current site and admin themes as a 'Themes' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
