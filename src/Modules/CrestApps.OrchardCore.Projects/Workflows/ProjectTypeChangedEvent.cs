using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a project type is added, changed or removed. Input: ProjectTypeId, Name, Active, Change.</summary>
public sealed class ProjectTypeChangedEvent(IStringLocalizer<ProjectTypeChangedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectTypeChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Type Changed"];
}
