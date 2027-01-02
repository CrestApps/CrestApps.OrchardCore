using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a project is closed. Input: ProjectId, Number, Name, CloseOverrideReason.</summary>
public sealed class ProjectClosedEvent(IStringLocalizer<ProjectClosedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectClosedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Closed"];
}
