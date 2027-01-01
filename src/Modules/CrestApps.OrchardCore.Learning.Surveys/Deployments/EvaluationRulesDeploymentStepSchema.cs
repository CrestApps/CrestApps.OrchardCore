using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Learning.Surveys.Deployments;

/// <summary>
/// Describes the training evaluation rules deployment step.
/// </summary>
internal sealed class EvaluationRulesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => nameof(EvaluationRulesDeploymentStep);

    /// <inheritdoc />
    protected override string DisplayText => "Training evaluation rules";

    /// <inheritdoc />
    protected override string Description => "Exports every rule that asks learners or their managers about a completed course.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
    {
        yield break;
    }
}
