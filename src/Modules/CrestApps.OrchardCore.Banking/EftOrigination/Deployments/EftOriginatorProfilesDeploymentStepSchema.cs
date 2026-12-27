using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Banking.EftOrigination.Deployments;

internal sealed class EftOriginatorProfilesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(EftOriginatorProfilesDeploymentStep);

    protected override string DisplayText => "EFT originators";

    protected override string Description => "Exports every EFT originator. Export the bank accounts they send from too.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
