using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Projects.Workflows;

internal sealed class SubmitChangeOrderTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(SubmitChangeOrderTask);

    protected override string DisplayText => "Submit Change Order";

    protected override string Description => "Submits a draft change order for approval.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("ChangeOrder", Text("The change order, by id."));
    }
}
