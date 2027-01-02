using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Projects.Deployments;

/// <summary>
/// Describes the project types deployment step.
/// </summary>
internal sealed class ProjectTypesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ProjectTypesDeploymentStep);

    protected override string DisplayText => "Project types";

    protected override string Description => "Exports every project type.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
