using CrestApps.Core.Handlers;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Invoicing.Models;
using CrestApps.OrchardCore.Projects.Core.Services;

namespace CrestApps.OrchardCore.Projects.Billing;

/// <summary>
/// Names the project of a billable item made for work on a project or one of its tasks, such as time posting's item of
/// time logged on a task, so billing review filters and groups it by project.
/// </summary>
internal sealed class ProjectBillableItemHandler : CatalogEntryHandlerBase<BillableItem>
{
    private readonly ProjectTaskStore _tasks;

    public ProjectBillableItemHandler(ProjectTaskStore tasks)
    {
        _tasks = tasks;
    }

    public override Task CreatingAsync(CreatingContext<BillableItem> context, CancellationToken cancellationToken = default)
        => NameProjectAsync(context.Model, cancellationToken);

    public override Task UpdatingAsync(UpdatingContext<BillableItem> context, CancellationToken cancellationToken = default)
        => NameProjectAsync(context.Model, cancellationToken);

    private async Task NameProjectAsync(BillableItem item, CancellationToken cancellationToken)
    {
        if (item is null || !string.IsNullOrEmpty(item.ProjectId) || item.Subject.IsEmpty)
        {
            return;
        }

        if (string.Equals(item.Subject.Kind, ProjectsConstants.RecordKinds.Project, StringComparison.Ordinal))
        {
            item.ProjectId = item.Subject.Id;
        }
        else if (string.Equals(item.Subject.Kind, ProjectsConstants.RecordKinds.ProjectTask, StringComparison.Ordinal)
            && await _tasks.FindByIdAsync(item.Subject.Id, cancellationToken) is { } task)
        {
            item.ProjectId = task.ProjectId;
        }
    }
}
