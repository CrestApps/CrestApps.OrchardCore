using CrestApps.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.YesSql.Core.Locking;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// The tasks and change orders a project owns: what happens to them when the project ends or is deleted. Every method
/// runs inside a change of the project that holds its lock.
/// </summary>
public sealed class ProjectContents
{
    private readonly ProjectTaskStore _tasks;
    private readonly ICatalogManager<ProjectTask> _taskManager;
    private readonly ChangeOrderStore _changeOrders;
    private readonly ICatalogManager<ChangeOrder> _changeOrderManager;
    private readonly ProjectRecordUse _use;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectContents"/> class.
    /// </summary>
    /// <param name="tasks">The task store.</param>
    /// <param name="taskManager">The task manager.</param>
    /// <param name="changeOrders">The change order store.</param>
    /// <param name="changeOrderManager">The change order manager.</param>
    /// <param name="use">Tells whether a record is still used.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public ProjectContents(
        ProjectTaskStore tasks,
        ICatalogManager<ProjectTask> taskManager,
        ChangeOrderStore changeOrders,
        ICatalogManager<ChangeOrder> changeOrderManager,
        ProjectRecordUse use,
        IStringLocalizer<ProjectContents> stringLocalizer)
    {
        _tasks = tasks;
        _taskManager = taskManager;
        _changeOrders = changeOrders;
        _changeOrderManager = changeOrderManager;
        _use = use;
        S = stringLocalizer;
    }

    /// <summary>
    /// Deletes the tasks and change orders of a project that is about to be deleted, unless the project or one of its
    /// tasks is still used.
    /// </summary>
    /// <param name="work">The locked change.</param>
    /// <param name="project">The project.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Why the project can't be deleted; empty when its tasks and change orders are deleted.</returns>
    public async Task<IReadOnlyList<string>> DeleteAsync(LockedChange work, Project project, CancellationToken cancellationToken = default)
    {
        if (await _use.FindUsageAsync(new RecordRef(ProjectsConstants.RecordKinds.Project, project.ItemId), cancellationToken) is { } projectUsage)
        {
            return [S["The project is in use and can't be deleted: {0}", projectUsage].Value];
        }

        var tasks = await work.ReadFreshListAsync(() => _tasks.ListByProjectAsync(project.ItemId, cancellationToken), ProjectsConstants.CollectionName);

        foreach (var task in tasks)
        {
            if (await _use.HasCostsAsync(project, task.ItemId, cancellationToken))
            {
                return [S["The task {0} has costs on the project, such as approved time, so the project can't be deleted.", task.Title].Value];
            }

            if (await _use.FindUsageAsync(new RecordRef(ProjectsConstants.RecordKinds.ProjectTask, task.ItemId), cancellationToken) is { } usage)
            {
                return [S["The task {0} is in use, so the project can't be deleted: {1}", task.Title, usage].Value];
            }
        }

        // A cancelled project's tasks can't be deleted one by one, so they go with the project.
        foreach (var task in tasks)
        {
            await _taskManager.DeleteAsync(task, cancellationToken);
        }

        foreach (var changeOrder in await _changeOrders.ListByProjectAsync(project.ItemId, cancellationToken))
        {
            await _changeOrderManager.DeleteAsync(changeOrder, cancellationToken);
        }

        return [];
    }

    /// <summary>
    /// Returns the change orders that wait for a decision to draft, in the commit that closes or cancels the project:
    /// nobody is left deciding something that can't be applied.
    /// </summary>
    /// <param name="work">The locked change.</param>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The change orders that went back to draft.</returns>
    public async Task<IReadOnlyList<ChangeOrder>> ReturnChangeOrdersAsync(LockedChange work, string projectId, CancellationToken cancellationToken = default)
    {
        var changeOrders = await work.ReadFreshListAsync(() => _changeOrders.ListByProjectAsync(projectId, cancellationToken), ProjectsConstants.CollectionName);
        var waiting = changeOrders.Where(changeOrder => changeOrder.Status == ChangeOrderStatus.Submitted).ToList();

        foreach (var changeOrder in waiting)
        {
            changeOrder.ReturnToDraft();
            await _changeOrderManager.UpdateAsync(changeOrder, null, cancellationToken);
        }

        return waiting;
    }
}
