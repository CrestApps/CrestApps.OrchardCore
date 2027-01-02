using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Integrations.Rmm.Portability;

internal sealed class RmmAccountMappingsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(RmmAccountMappingsDeploymentStep);

    protected override string DisplayText => "RMM account mappings";

    protected override string Description => "Exports every RMM account mapping.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
