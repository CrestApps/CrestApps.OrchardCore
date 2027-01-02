using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a project is deleted. Input: ProjectId, Number, Name, AccountId, Status.</summary>
public sealed class ProjectDeletedEvent(IStringLocalizer<ProjectDeletedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectDeletedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Deleted"];
}
