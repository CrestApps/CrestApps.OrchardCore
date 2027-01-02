using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a recalculation moves a task's dates. Input: ProjectId, TaskId, Number, Title, StartUtc, FinishUtc, Critical.</summary>
public sealed class ProjectTaskRescheduledEvent(IStringLocalizer<ProjectTaskRescheduledEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectTaskRescheduledEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Task Rescheduled"];
}
