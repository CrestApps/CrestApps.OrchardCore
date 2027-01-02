using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.ResourcePlanning.Workflows;

internal sealed class SetCapacityContractTaskSchema : ResourcePlanningTaskSchema
{
    public override string Name => nameof(SetCapacityContractTask);

    protected override string DisplayText => "Set Capacity Contract";

    protected override string Description => "Sets a person's contracted hours on their capacity profile, a day's or a week's, making the profile when they have none.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("StaffMember", Text("The staff member, by id."));
        yield return ("Hours", Text("The contracted hours, such as 7.5."));
        yield return ("Per", Text("Day or Week."));
    }
}
