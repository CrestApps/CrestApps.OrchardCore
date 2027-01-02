using CrestApps.OrchardCore.Projects.Workflows;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Projects.Templates;

internal sealed class SetProjectTemplateActiveTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(SetProjectTemplateActiveTask);

    protected override string DisplayText => "Set Project Template Active";

    protected override string Description => "Turns a project template on or off.";

    protected override IEnumerable<string> Outcomes => ["Done", "NotFound"];

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Template", Text("The template, by id or name."));
        yield return ("Active", Text("true to turn the template on, false to turn it off."));
    }
}
