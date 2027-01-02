using CrestApps.OrchardCore.Projects.Workflows;

namespace CrestApps.OrchardCore.Projects.Templates;

internal sealed class ProjectTemplateChangedEventSchema : ProjectsEventSchema
{
    public override string Name => nameof(ProjectTemplateChangedEvent);

    protected override string DisplayText => "Project Template Changed";

    protected override string Description => "Starts when a project template is added, changed or removed. Input: ProjectTemplateId, Name, Active and Change (Created, Updated or Deleted).";
}
