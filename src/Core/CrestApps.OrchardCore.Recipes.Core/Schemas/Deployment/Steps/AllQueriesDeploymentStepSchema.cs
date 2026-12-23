using Json.Schema;

namespace CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment.Steps;

/// <summary>
/// Describes the <c>AllQueriesDeploymentStep</c> deployment step payload.
/// </summary>
public sealed class AllQueriesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    /// <inheritdoc />
    public override string StepType => "AllQueriesDeploymentStep";

    /// <inheritdoc />
    protected override string DisplayText => "All queries";

    /// <inheritdoc />
    protected override string Description => "Exports every query as a 'Queries' recipe step.";

    /// <inheritdoc />
    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
