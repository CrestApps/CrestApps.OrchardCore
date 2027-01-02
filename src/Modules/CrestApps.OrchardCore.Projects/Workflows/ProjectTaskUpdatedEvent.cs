using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a project task is saved. Input: ProjectId, TaskId, Number, Title, Status, AssigneeUserId.</summary>
public sealed class ProjectTaskUpdatedEvent(IStringLocalizer<ProjectTaskUpdatedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectTaskUpdatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Task Updated"];
}
