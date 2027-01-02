using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

internal sealed class BookAllocationTaskSchema : ResourcePlanningTaskSchema
{
    public override string Name => nameof(BookAllocationTask);

    protected override string DisplayText => "Book Allocation";

    protected override string Description => "Books hours of a person or a work role for a piece of work; confirmed hours over capacity need a reason.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("StaffMember", Text("The staff member, by id; empty books a work role."));
        yield return ("WorkRole", Text("The work role, by id."));
        yield return ("WorkItem", Text("The work, as Kind:Id."));
        yield return ("StartDate", Text("The first day, yyyy-MM-dd."));
        yield return ("EndDate", Text("The last day, yyyy-MM-dd."));
        yield return ("Hours", Text("The hours, such as 4 or 7.5."));
        yield return ("Per", Text("Day for each working day, or Total for all of them."));
        yield return ("Kind", Text("Soft or Hard."));
        yield return ("Reason", Text("Why confirmed hours may go over capacity."));
    }
}
