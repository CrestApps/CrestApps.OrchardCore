using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>AllDataTranslationsDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class AllDataTranslationsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "AllDataTranslationsDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "All data translations";

    /// <inheritdoc />
    protected override string Description => "Exports every translation of data strings as a 'DynamicDataTranslations' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
