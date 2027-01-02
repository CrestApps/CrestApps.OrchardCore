using CrestApps.OrchardCore.Projects.Workflows;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using Json.Schema;

namespace CrestApps.OrchardCore.Projects.Templates;

internal sealed class CreateProjectFromTemplateTaskSchema : ProjectsTaskSchema
{
    public override string Name => nameof(CreateProjectFromTemplateTask);

    protected override string DisplayText => "Create Project From Template";

    protected override string Description => "Creates a project from a template: its phases, tasks with their work roles, dependencies and budget, then works out its schedule.";

    protected override IEnumerable<(string Name, JsonSchemaBuilder Schema)> GetPropertyDefinitions(WorkflowActivitySchemaContext context)
    {
        yield return ("Template", Text("The template, by id or name."));
        yield return ("ProjectName", Text("The new project's name; the template's name when empty."));
        yield return ("Account", Text("The account the project is for."));
        yield return ("StartDate", Text("The start day, yyyy-MM-dd."));
    }
}
