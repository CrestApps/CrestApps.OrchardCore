using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>AdminMenuDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class AdminMenuDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "AdminMenuDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "Admin menus";

    /// <inheritdoc />
    protected override string Description => "Exports every admin menu as an 'AdminMenu' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
