using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// The schema of the stock holds deployment step.
/// </summary>
internal sealed class StockHoldsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(StockHoldsDeploymentStep);

    protected override string DisplayText => "Stock holds";

    protected override string Description => "Exports the stock held for demands, such as purchase requisitions, by demand, item and location.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
