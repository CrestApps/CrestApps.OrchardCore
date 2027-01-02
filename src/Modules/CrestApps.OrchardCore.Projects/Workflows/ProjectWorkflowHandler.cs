using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// Starts the created, updated and deleted events of projects, whoever saved them (the editor, a recipe, a service).
/// </summary>
internal sealed class ProjectWorkflowHandler : CatalogEntryHandlerBase<Project>
{
    public override Task CreatedAsync(CreatedContext<Project> context, CancellationToken cancellationToken = default)
        => Trigger(nameof(ProjectCreatedEvent), context.Model);

    public override Task UpdatedAsync(UpdatedContext<Project> context, CancellationToken cancellationToken = default)
        => Trigger(nameof(ProjectUpdatedEvent), context.Model);

    public override Task DeletedAsync(DeletedContext<Project> context, CancellationToken cancellationToken = default)
        => Trigger(nameof(ProjectDeletedEvent), context.Model);

    private static Task Trigger(string eventName, Project project)
    {
        ProjectsWorkflowTrigger.Trigger(eventName, ProjectWorkflowInput.Of(project), project.ItemId);

        return Task.CompletedTask;
    }
}
