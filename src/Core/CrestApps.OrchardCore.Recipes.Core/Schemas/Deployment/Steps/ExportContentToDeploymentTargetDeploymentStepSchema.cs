using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>ExportContentToDeploymentTargetDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class ExportContentToDeploymentTargetDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "ExportContentToDeploymentTargetDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "Export content to deployment target";

    /// <inheritdoc />
    protected override string Description => "Exports the content items selected in the content list as a 'Content' recipe step. It exports nothing when the plan runs on its own.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
