using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a task is added to a project. Input: ProjectId, TaskId, Number, Title, Status, AssigneeUserId.</summary>
public sealed class ProjectTaskCreatedEvent(IStringLocalizer<ProjectTaskCreatedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectTaskCreatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Task Created"];
}
