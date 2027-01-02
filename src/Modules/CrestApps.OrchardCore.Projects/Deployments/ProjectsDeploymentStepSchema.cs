using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Projects.Deployments;

/// <summary>
/// Describes the projects deployment step.
/// </summary>
internal sealed class ProjectsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ProjectsDeploymentStep);

    protected override string DisplayText => "Projects";

    protected override string Description => "Exports every project, with its phases, team, budget lines and baselines.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
