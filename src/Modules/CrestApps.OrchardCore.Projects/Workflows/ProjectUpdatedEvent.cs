using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a project is saved. Input: ProjectId, Number, Name, AccountId, Status.</summary>
public sealed class ProjectUpdatedEvent(IStringLocalizer<ProjectUpdatedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectUpdatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Updated"];
}
