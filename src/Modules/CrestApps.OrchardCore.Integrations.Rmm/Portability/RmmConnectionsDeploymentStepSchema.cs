using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Integrations.Rmm.Portability;

internal sealed class RmmConnectionsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(RmmConnectionsDeploymentStep);

    protected override string DisplayText => "RMM connections";

    protected override string Description => "Exports every RMM connection, without credentials (they stay in data connections).";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
