using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a project's status changes. Input: ProjectId, Number, Name, Status, PreviousStatus.</summary>
public sealed class ProjectStatusChangedEvent(IStringLocalizer<ProjectStatusChangedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectStatusChangedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Status Changed"];
}
