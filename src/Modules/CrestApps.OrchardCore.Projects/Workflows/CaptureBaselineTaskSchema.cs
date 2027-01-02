using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Projects.Workflows;

internal sealed class CaptureBaselineTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(CaptureBaselineTask);

    protected override string DisplayText => "Capture Baseline";

    protected override string Description => "Captures a baseline of a project's schedule, effort and budget; a project keeps at most 10.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Project", Text("The project, by id or number."));
        yield return ("Title", Text("The baseline's name; numbered when empty."));
    }
}
