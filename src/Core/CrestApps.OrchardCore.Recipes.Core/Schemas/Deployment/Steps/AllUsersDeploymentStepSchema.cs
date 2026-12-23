using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>AllUsersDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class AllUsersDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "AllUsersDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "All users";

    /// <inheritdoc />
    protected override string Description => "Exports every user, including the password hashes, as a 'Users' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
