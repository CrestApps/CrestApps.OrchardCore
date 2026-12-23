using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>AllWorkflowTypeDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class AllWorkflowTypeDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "AllWorkflowTypeDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "All workflow types";

    /// <inheritdoc />
    protected override string Description => "Exports every workflow type as a 'WorkflowType' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
