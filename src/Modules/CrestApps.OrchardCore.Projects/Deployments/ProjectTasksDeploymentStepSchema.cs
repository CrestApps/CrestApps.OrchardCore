using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Projects.Deployments;

/// <summary>
/// Describes the project tasks deployment step.
/// </summary>
internal sealed class ProjectTasksDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ProjectTasksDeploymentStep);

    protected override string DisplayText => "Project tasks";

    protected override string Description => "Exports every project task and milestone.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
