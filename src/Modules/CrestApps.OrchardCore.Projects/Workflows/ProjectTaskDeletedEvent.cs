using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a project task is deleted. Input: ProjectId, TaskId, Number, Title, Status, AssigneeUserId.</summary>
public sealed class ProjectTaskDeletedEvent(IStringLocalizer<ProjectTaskDeletedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectTaskDeletedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Task Deleted"];
}
