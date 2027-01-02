using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

internal sealed class EstimatesDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(EstimatesDeploymentStep);

    protected override string DisplayText => "Estimates";

    protected override string Description => "Exports every estimate, drafts and sent, with its number, lines, totals, acceptance and history.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
