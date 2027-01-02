using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

internal sealed class ConfirmAllocationTaskSchema : ResourcePlanningTaskSchema
{
    public override string Name => nameof(ConfirmAllocationTask);

    protected override string DisplayText => "Confirm Allocation";

    protected override string Description => "Confirms a tentative allocation; confirmed hours over capacity need a reason.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Allocation", Text("The allocation, by id."));
        yield return ("Reason", Text("Why the hours may go over capacity."));
    }
}
