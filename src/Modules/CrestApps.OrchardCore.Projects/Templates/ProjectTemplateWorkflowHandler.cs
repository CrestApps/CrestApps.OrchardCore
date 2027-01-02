using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Workflows;

namespace CrestApps.OrchardCore.Projects.Templates;

/// <summary>
/// Starts <see cref="ProjectTemplateChangedEvent"/> after a template is saved or removed.
/// </summary>
internal sealed class ProjectTemplateWorkflowHandler : CatalogEntryHandlerBase<ProjectTemplate>
{
    public override Task CreatedAsync(CreatedContext<ProjectTemplate> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Created");

    public override Task UpdatedAsync(UpdatedContext<ProjectTemplate> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Updated");

    public override Task DeletedAsync(DeletedContext<ProjectTemplate> context, CancellationToken cancellationToken = default)
        => Trigger(context.Model, "Deleted");

    private static Task Trigger(ProjectTemplate template, string change)
    {
        ProjectsWorkflowTrigger.Trigger(nameof(ProjectTemplateChangedEvent), new Dictionary<string, object>
        {
            ["ProjectTemplateId"] = template.ItemId,
            ["Name"] = template.Name,
            ["Active"] = template.Active,
            ["Change"] = change,
        }, template.ItemId);

        return Task.CompletedTask;
    }
}
