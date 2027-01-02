using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// Starts the created, updated and deleted events of project tasks.
/// </summary>
internal sealed class ProjectTaskWorkflowHandler : CatalogEntryHandlerBase<ProjectTask>
{
    public override Task CreatedAsync(CreatedContext<ProjectTask> context, CancellationToken cancellationToken = default)
        => Trigger(nameof(ProjectTaskCreatedEvent), context.Model);

    public override Task UpdatedAsync(UpdatedContext<ProjectTask> context, CancellationToken cancellationToken = default)
        => Trigger(nameof(ProjectTaskUpdatedEvent), context.Model);

    public override Task DeletedAsync(DeletedContext<ProjectTask> context, CancellationToken cancellationToken = default)
        => Trigger(nameof(ProjectTaskDeletedEvent), context.Model);

    private static Task Trigger(string eventName, ProjectTask task)
    {
        ProjectsWorkflowTrigger.Trigger(eventName, ProjectWorkflowInput.Of(task), task.ItemId);

        return Task.CompletedTask;
    }
}
