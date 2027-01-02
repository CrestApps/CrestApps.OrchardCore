using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// Keeps project tasks in the Projects collection.
/// </summary>
public sealed class ProjectTaskStore : DocumentCatalog<ProjectTask, ProjectTaskIndex>
{
    // A value no id ever has, so an empty list matches nothing in an IN clause.
    private static readonly string[] _none = ["\u0000"];

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTaskStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ProjectTaskStore(ISession session)
        : base(session)
    {
        CollectionName = ProjectsConstants.CollectionName;
    }

    /// <summary>
    /// Lists the tasks of a project, in their order.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tasks.</returns>
    public async Task<IReadOnlyList<ProjectTask>> ListByProjectAsync(string projectId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(projectId))
        {
            return [];
        }

        var tasks = await Session.Query<ProjectTask, ProjectTaskIndex>(index => index.ProjectId == projectId, collection: CollectionName)
            .OrderBy(index => index.SortOrder)
            .ThenBy(index => index.Id)
            .ListAsync(cancellationToken);

        return await LoadedAsync(tasks);
    }

    /// <summary>
    /// Finds a task by its id or its number.
    /// </summary>
    /// <param name="key">The id or number.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The task, or <see langword="null"/>.</returns>
    public async Task<ProjectTask> FindByKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        if (await FindByIdAsync(key, cancellationToken) is { } task)
        {
            return task;
        }

        var byNumber = await Session.Query<ProjectTask, ProjectTaskIndex>(index => index.Number == key, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);

        return byNumber is null ? null : await LoadedAsync(byNumber);
    }

    /// <summary>
    /// Lists, a page at a time, the tasks of some projects in some statuses, by order.
    /// </summary>
    /// <param name="projectIds">The projects, or <see langword="null"/> for every project.</param>
    /// <param name="statuses">The statuses.</param>
    /// <param name="assigneeUserId">The assignee, <see cref="string.Empty"/> for unassigned, or <see langword="null"/> for anyone.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to take.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tasks and how many match.</returns>
    public async Task<(IReadOnlyList<ProjectTask> Tasks, int Count)> ListAsync(
        IReadOnlyCollection<string> projectIds,
        IReadOnlyCollection<string> statuses,
        string assigneeUserId,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        var anyProject = projectIds is null;
        var ids = projectIds is { Count: > 0 } ? projectIds.ToArray() : _none;
        var states = statuses is { Count: > 0 } ? statuses.ToArray() : _none;
        var query = anyProject
            ? Session.Query<ProjectTask, ProjectTaskIndex>(index => index.Status.IsIn(states), collection: CollectionName)
            : Session.Query<ProjectTask, ProjectTaskIndex>(index => index.ProjectId.IsIn(ids) && index.Status.IsIn(states), collection: CollectionName);

        if (assigneeUserId is { Length: 0 })
        {
            query = query.Where(index => index.AssigneeUserId == null);
        }
        else if (assigneeUserId is not null)
        {
            query = query.Where(index => index.AssigneeUserId == assigneeUserId);
        }

        var count = await query.CountAsync(cancellationToken);
        var page = await query.OrderBy(index => index.SortOrder).ThenBy(index => index.Id).Skip(skip).Take(take).ListAsync(cancellationToken);

        return (await LoadedAsync(page), count);
    }
}
