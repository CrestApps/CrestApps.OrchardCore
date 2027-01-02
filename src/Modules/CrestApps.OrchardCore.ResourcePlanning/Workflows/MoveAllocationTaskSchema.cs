using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

internal sealed class MoveAllocationTaskSchema : ResourcePlanningTaskSchema
{
    public override string Name => nameof(MoveAllocationTask);

    protected override string DisplayText => "Move Allocation";

    protected override string Description => "Moves an allocation to other dates, keeping its hours and kind.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Allocation", Text("The allocation, by id."));
        yield return ("StartDate", Text("The new first day, yyyy-MM-dd."));
        yield return ("EndDate", Text("The new last day, yyyy-MM-dd; empty keeps the length."));
    }
}
