using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Workflows;

/// <summary>
/// Starts <see cref="ProjectTypeChangedEvent"/> after a project type is saved or removed.
/// </summary>
internal sealed class ProjectTypeWorkflowHandler : CatalogEntryHandlerBase<ProjectType>
{
    public override Task CreatedAsync(CreatedContext<ProjectType> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<ProjectType> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<ProjectType> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(ProjectType type, string change)
    {
        ProjectsWorkflowTrigger.Trigger(nameof(ProjectTypeChangedEvent), new Dictionary<string, object>
        {
            ["ProjectTypeId"] = type.ItemId,
            ["Name"] = type.Name,
            ["Active"] = type.Active,
            ["Change"] = change,
        }, type.ItemId);

        return Task.CompletedTask;
    }
}
