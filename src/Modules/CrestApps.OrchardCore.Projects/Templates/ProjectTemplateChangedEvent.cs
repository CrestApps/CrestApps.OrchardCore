using CrestApps.OrchardCore.Projects.Workflows;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Templates;

/// <summary>Starts when a project template is added, changed or removed. Input: ProjectTemplateId, Name, Active, Change.</summary>
public sealed class ProjectTemplateChangedEvent(IStringLocalizer<ProjectTemplateChangedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectTemplateChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Template Changed"];
}
