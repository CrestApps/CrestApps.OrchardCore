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
}
