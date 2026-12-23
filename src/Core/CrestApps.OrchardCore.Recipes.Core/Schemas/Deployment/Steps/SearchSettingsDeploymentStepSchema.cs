using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>SearchSettingsDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class SearchSettingsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "SearchSettingsDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "Search settings";

    /// <inheritdoc />
    protected override string Description => "Exports the search settings as a 'Settings' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
