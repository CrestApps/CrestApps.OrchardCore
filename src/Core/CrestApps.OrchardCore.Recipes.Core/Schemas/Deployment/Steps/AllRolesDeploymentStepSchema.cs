using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>AllRolesDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class AllRolesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "AllRolesDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "All roles";

    /// <inheritdoc />
    protected override string Description => "Exports every role and its permissions as a 'Roles' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
