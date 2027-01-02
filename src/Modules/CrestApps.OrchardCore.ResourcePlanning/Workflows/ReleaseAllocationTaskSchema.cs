using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

internal sealed class ReleaseAllocationTaskSchema : ResourcePlanningTaskSchema
{
    public override string Name => nameof(ReleaseAllocationTask);

    protected override string DisplayText => "Release Allocation";

    protected override string Description => "Releases an allocation: its hours no longer count as booked.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Allocation", Text("The allocation, by id."));
        yield return ("Reason", Text("Why."));
    }
}
