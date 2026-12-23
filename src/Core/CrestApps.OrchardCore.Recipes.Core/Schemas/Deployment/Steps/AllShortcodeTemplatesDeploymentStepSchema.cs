using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>AllShortcodeTemplatesDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class AllShortcodeTemplatesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "AllShortcodeTemplatesDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "All shortcode templates";

    /// <inheritdoc />
    protected override string Description => "Exports every shortcode template as a 'ShortcodeTemplates' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
