using CrestApps.OrchardCore.Recipes.Core.Schemas.Deployment;
using Json.Schema;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// The schema of the serial numbers deployment step.
/// </summary>
internal sealed class TrackedUnitsDeploymentStepSchema : DeploymentStepSchemaDefinitionBase
{
    public override string StepType => nameof(TrackedUnitsDeploymentStep);

    protected override string DisplayText => "Serial numbers and lots";

    protected override string Description => "Exports every serial number and lot, with where it is, what is left and to whom it was issued.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(DeploymentStepSchemaContext context)
        => [];
}
