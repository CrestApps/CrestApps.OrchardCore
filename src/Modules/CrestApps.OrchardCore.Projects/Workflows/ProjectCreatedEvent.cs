using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>Starts when a project is created. Input: ProjectId, Number, Name, AccountId, Status.</summary>
public sealed class ProjectCreatedEvent(IStringLocalizer<ProjectCreatedEvent> stringLocalizer) : ProjectsEventActivity(stringLocalizer)
{
    /// <inheritdoc/>
    public override string Name => nameof(ProjectCreatedEvent);

    /// <inheritdoc/>
    public override LocalizedString DisplayText => S["Project Created"];
}
