using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Banking.AchOrigination.Deployments;

internal sealed class AchOriginatorProfilesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(AchOriginatorProfilesDeploymentStep);

    protected override string DisplayText => "ACH originators";

    protected override string Description => "Exports every ACH originator. Export the bank accounts they send from too.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
