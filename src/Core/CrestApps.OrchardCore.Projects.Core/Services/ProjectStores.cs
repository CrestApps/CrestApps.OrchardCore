using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.YesSql.Core.Services;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// Keeps projects in the Projects collection.
/// </summary>
public sealed class ProjectStore : DocumentCatalog<Project, ProjectIndex>
{
    // A value no id ever has, so an empty list matches nothing in an IN clause.
    private static readonly string[] _none = ["\u0000"];

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ProjectStore(ISession session)
        : base(session)
    {
        CollectionName = ProjectsConstants.CollectionName;
    }

    /// <summary>
    /// Lists the projects a scope allows, filtered and a page at a time, newest first.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="query">The filter and page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The projects and how many match.</returns>
    public async Task<(IReadOnlyList<Project> Projects, int Count)> ListAsync(ProjectScope scope, ProjectListQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(query);

        var all = scope.All;
        var ids = scope.ProjectIds is { Count: > 0 } ? scope.ProjectIds.ToArray() : _none;
        var status = query.Status?.ToString();
        var search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim();
        var accountId = query.AccountId;
        var managerId = query.ManagerUserId;

        var projects = all
            ? Session.Query<Project, ProjectIndex>(collection: CollectionName)
            : Session.Query<Project, ProjectIndex>(index => index.ItemId.IsIn(ids), collection: CollectionName);

        if (status is not null)
        {
            projects = projects.Where(index => index.Status == status);
        }

        if (!string.IsNullOrEmpty(accountId))
        {
            projects = projects.Where(index => index.AccountId == accountId);
        }

        if (!string.IsNullOrEmpty(managerId))
        {
            projects = projects.Where(index => index.ManagerUserId == managerId);
        }

        if (search is not null)
        {
            projects = projects.Where(index => index.Name.Contains(search) || index.Number.Contains(search));
        }

        var count = await projects.CountAsync(cancellationToken);
        var page = await projects
            .OrderByDescending(index => index.CreatedUtc)
            .ThenByDescending(index => index.Id)
            .Skip(Math.Max(0, query.Skip))
            .Take(Math.Clamp(query.Take, 1, 200))
            .ListAsync(cancellationToken);

        return (await LoadedAsync(page), count);
    }

    /// <summary>
    /// Finds a project by its id or its number.
    /// </summary>
    /// <param name="key">The id or number.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or <see langword="null"/>.</returns>
    public async Task<Project> FindByKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        if (await FindByIdAsync(key, cancellationToken) is { } project)
        {
            return project;
        }

        var byNumber = await Session.Query<Project, ProjectIndex>(index => index.Number == key, collection: CollectionName).FirstOrDefaultAsync(cancellationToken);

        return byNumber is null ? null : await LoadedAsync(byNumber);
    }

    /// <summary>
    /// Lists the ids of the projects a user manages or is on the team of.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project ids.</returns>
    public async Task<IReadOnlyList<string>> ListMemberProjectIdsAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId))
        {
            return [];
        }

        var rows = await Session.QueryIndex<ProjectMemberIndex>(index => index.UserId == userId, collection: CollectionName)
            .ListAsync(cancellationToken);

        return [.. rows.Select(row => row.ProjectId).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Finds the projects of an estimate.
    /// </summary>
    /// <param name="estimateId">The estimate.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The projects.</returns>
    public async Task<IReadOnlyList<Project>> ListByEstimateAsync(string estimateId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(estimateId))
        {
            return [];
        }

        return await LoadedAsync(await Session.Query<Project, ProjectIndex>(index => index.EstimateId == estimateId, collection: CollectionName).ListAsync(cancellationToken));
    }

    /// <summary>
    /// Finds the projects of an agreement.
    /// </summary>
    /// <param name="agreementId">The agreement.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The projects.</returns>
    public async Task<IReadOnlyList<Project>> ListByAgreementAsync(string agreementId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(agreementId))
        {
            return [];
        }

        return await LoadedAsync(await Session.Query<Project, ProjectIndex>(index => index.AgreementId == agreementId, collection: CollectionName).ListAsync(cancellationToken));
    }
}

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
    /// Counts the tasks of a project.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>How many tasks it has.</returns>
    public Task<int> CountByProjectAsync(string projectId, CancellationToken cancellationToken = default)
        => Session.QueryIndex<ProjectTaskIndex>(index => index.ProjectId == projectId, collection: CollectionName).CountAsync(cancellationToken);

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

/// <summary>
/// Keeps project types in the Projects collection.
/// </summary>
public sealed class ProjectTypeStore : DocumentCatalog<ProjectType, ProjectTypeIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTypeStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ProjectTypeStore(ISession session)
        : base(session)
    {
        CollectionName = ProjectsConstants.CollectionName;
    }

    /// <summary>
    /// Finds the type with a name, whatever its case.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The type, or <see langword="null"/>.</returns>
    public async Task<ProjectType> FindByNameAsync(string name, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        var type = await Session.Query<ProjectType, ProjectTypeIndex>(index => index.Name == name.Trim(), collection: CollectionName).FirstOrDefaultAsync(cancellationToken);

        return type is null ? null : await LoadedAsync(type);
    }
}

/// <summary>
/// Keeps project templates in the Projects collection.
/// </summary>
public sealed class ProjectTemplateStore : DocumentCatalog<ProjectTemplate, ProjectTemplateIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectTemplateStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ProjectTemplateStore(ISession session)
        : base(session)
    {
        CollectionName = ProjectsConstants.CollectionName;
    }

    /// <summary>
    /// Lists the templates new projects may start from, by name.
    /// </summary>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The templates.</returns>
    public async Task<IReadOnlyList<ProjectTemplate>> ListActiveAsync(CancellationToken cancellationToken = default)
        => await LoadedAsync(await Session.Query<ProjectTemplate, ProjectTemplateIndex>(index => index.Active, collection: CollectionName)
            .OrderBy(index => index.Name)
            .ListAsync(cancellationToken));
}

/// <summary>
/// Keeps change orders in the Projects collection.
/// </summary>
public sealed class ChangeOrderStore : DocumentCatalog<ChangeOrder, ChangeOrderIndex>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ChangeOrderStore"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public ChangeOrderStore(ISession session)
        : base(session)
    {
        CollectionName = ProjectsConstants.CollectionName;
    }

    /// <summary>
    /// Reads a change order as the database holds it now, not the copy this unit of work may have loaded before.
    /// </summary>
    /// <param name="changeOrderId">The change order.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change order, or <see langword="null"/> when there is none.</returns>
    public async Task<ChangeOrder> FindCommittedAsync(string changeOrderId, CancellationToken cancellationToken = default)
    {
        if (await FindByIdAsync(changeOrderId, cancellationToken) is not { } tracked)
        {
            return null;
        }

        Session.Detach(tracked, CollectionName);

        return await FindByIdAsync(changeOrderId, cancellationToken);
    }

    /// <summary>
    /// Lists the change orders of a project, newest first.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change orders.</returns>
    public async Task<IReadOnlyList<ChangeOrder>> ListByProjectAsync(string projectId, CancellationToken cancellationToken = default)
        => string.IsNullOrEmpty(projectId)
            ? []
            : await LoadedAsync(await Session.Query<ChangeOrder, ChangeOrderIndex>(index => index.ProjectId == projectId, collection: CollectionName)
                .OrderByDescending(index => index.CreatedUtc)
                .ThenByDescending(index => index.Id)
                .ListAsync(cancellationToken));

    /// <summary>
    /// Lists the decided change orders (approved, applied or rejected), oldest first, such as to find the ones a person
    /// decided for a personal data request.
    /// </summary>
    /// <param name="take">How many at most.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The change orders.</returns>
    public async Task<IReadOnlyList<ChangeOrder>> ListDecidedAsync(int take, CancellationToken cancellationToken = default)
    {
        if (take <= 0)
        {
            return [];
        }

        var decided = new[] { nameof(ChangeOrderStatus.Approved), nameof(ChangeOrderStatus.Applied), nameof(ChangeOrderStatus.Rejected) };

        return await LoadedAsync(await Session.Query<ChangeOrder, ChangeOrderIndex>(index => index.Status.IsIn(decided), collection: CollectionName)
            .OrderBy(index => index.CreatedUtc)
            .ThenBy(index => index.Id)
            .Take(take)
            .ListAsync(cancellationToken));
    }
}
