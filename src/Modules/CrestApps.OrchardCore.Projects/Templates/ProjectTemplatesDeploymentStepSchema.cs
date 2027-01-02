using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Projects.Templates;

/// <summary>
/// Describes the project templates deployment step.
/// </summary>
internal sealed class ProjectTemplatesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(ProjectTemplatesDeploymentStep);

    protected override string DisplayText => "Project templates";

    protected override string Description => "Exports every project template.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
