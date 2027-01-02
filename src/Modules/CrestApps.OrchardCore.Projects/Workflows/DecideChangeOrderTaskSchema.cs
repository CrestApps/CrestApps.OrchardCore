using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Projects.Workflows;

internal sealed class DecideChangeOrderTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(DecideChangeOrderTask);

    protected override string DisplayText => "Decide Change Order";

    protected override string Description => "Approves a submitted change order, adding its budget line to the project, or rejects it.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("ChangeOrder", Text("The change order, by id."));
        yield return ("Status", Text("Approved or Rejected."));
        yield return ("Reason", Text("The note kept with the decision."));
    }
}
