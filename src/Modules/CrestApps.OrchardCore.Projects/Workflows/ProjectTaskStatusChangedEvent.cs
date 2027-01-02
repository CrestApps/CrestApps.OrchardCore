using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a project task's status changes. Input: ProjectId, TaskId, Number, Title, Status, PreviousStatus.</summary>
public sealed class ProjectTaskStatusChangedEvent(IStringLocalizer<ProjectTaskStatusChangedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectTaskStatusChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Task Status Changed"];
}
