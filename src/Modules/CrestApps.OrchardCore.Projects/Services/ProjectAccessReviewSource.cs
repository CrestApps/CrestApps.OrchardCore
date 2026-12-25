using CrestApps.OrchardCore.Projects.Core.Indexes;
using CrestApps.OrchardCore.Users;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Gives the access review the projects each user manages or is on the team of. With the View Own Projects permission,
/// those are the projects (with their tasks, time and costs where allowed) the user sees.
/// </summary>
internal sealed class ProjectAccessReviewSource : IAccessReviewSource
{
    public const string ScopeKind = "Project";
    public const string ManagerRole = "Manager";
    public const string TeamMemberRole = "Team member";

    private readonly ISession _session;

    public ProjectAccessReviewSource(ISession session)
    {
        _session = session;
    }

    public string Name => "Projects";

    public async Task<IReadOnlyList<AccessReviewMembership>> ListAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userIds);

        var ids = userIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();

        if (ids.Length == 0)
        {
            return [];
        }

        // A page holds at most a hundred users; each lookup reads the index rows of their projects only.
        var managed = await _session.QueryIndex<ProjectIndex>(index => index.ManagerUserId.IsIn(ids), ProjectsConstants.CollectionName).ListAsync(cancellationToken);
        var teams = await _session.QueryIndex<ProjectMemberIndex>(index => index.UserId.IsIn(ids), ProjectsConstants.CollectionName).ListAsync(cancellationToken);
        var projectIds = teams.Select(row => row.ProjectId).Where(id => id is not null).Distinct(StringComparer.Ordinal).ToArray();
        var projects = managed.ToDictionary(row => row.ItemId, StringComparer.Ordinal);

        if (projectIds.Any(id => !projects.ContainsKey(id)))
        {
            var missing = projectIds.Where(id => !projects.ContainsKey(id)).ToArray();

            foreach (var row in await _session.QueryIndex<ProjectIndex>(index => index.ItemId.IsIn(missing), ProjectsConstants.CollectionName).ListAsync(cancellationToken))
            {
                projects[row.ItemId] = row;
            }
        }

        var memberships = new List<AccessReviewMembership>();

        foreach (var row in managed)
        {
            memberships.Add(Membership(row.ManagerUserId, row, ManagerRole));
        }

        foreach (var row in teams.DistinctBy(item => (item.ProjectId, item.UserId)))
        {
            if (row.ProjectId is not null && projects.TryGetValue(row.ProjectId, out var project) && !string.Equals(project.ManagerUserId, row.UserId, StringComparison.Ordinal))
            {
                memberships.Add(Membership(row.UserId, project, TeamMemberRole));
            }
        }

        return memberships;
    }

    private static AccessReviewMembership Membership(string userId, ProjectIndex project, string role)
        => new()
        {
            UserId = userId,
            ScopeKind = ScopeKind,
            ScopeId = project.ItemId,
            ScopeName = string.IsNullOrEmpty(project.Number) ? project.Name : $"{project.Number} {project.Name}",
            Role = role,
        };
}
