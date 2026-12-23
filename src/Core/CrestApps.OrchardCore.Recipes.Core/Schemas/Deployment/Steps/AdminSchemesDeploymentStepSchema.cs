using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>AdminSchemesDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class AdminSchemesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "AdminSchemesDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "Admin schemes";

    /// <inheritdoc />
    protected override string Description => "Exports every scheme of The Admin Theme and the default scheme of the site as an 'AdminSchemes' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
