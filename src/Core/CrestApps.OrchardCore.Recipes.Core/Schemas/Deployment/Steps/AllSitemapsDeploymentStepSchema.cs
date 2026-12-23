using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>AllSitemapsDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class AllSitemapsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "AllSitemapsDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "All sitemaps";

    /// <inheritdoc />
    protected override string Description => "Exports every sitemap and sitemap index as a 'Sitemaps' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
