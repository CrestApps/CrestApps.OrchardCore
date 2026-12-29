using System.Security.Claims;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.TimeTracker;
using CrestApps.OrchardCore.TimeTracker.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Who logs time on a project's tasks: a person with <see cref="TimeTrackerPermissions.TrackOwnTime"/> who sees the
/// project and is on it as the task's assignee, one of the team or the manager, while the project is open. Seeing every
/// project is not enough. The page asks before it shows the form and before it saves, and the task's row asks before it
/// offers the action.
/// </summary>
internal sealed class ProjectTimeAccess
{
    private readonly IProjectAccessService _access;
    private readonly IAuthorizationService _authorizationService;
    private readonly IEnumerable<ITimeStageManager> _stages;

    public ProjectTimeAccess(IProjectAccessService access, IAuthorizationService authorizationService, IEnumerable<ITimeStageManager> stages)
    {
        _access = access;
        _authorizationService = authorizationService;
        _stages = stages;
    }

    /// <summary>
    /// Whether a person may log time on a task.
    /// </summary>
    /// <param name="user">The person.</param>
    /// <param name="project">The task's project.</param>
    /// <param name="task">The task.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> when they may; never while Time Tracker is off.</returns>
    public async Task<bool> CanLogAsync(ClaimsPrincipal user, Project project, ProjectTask task, CancellationToken cancellationToken = default)
        => _stages.Any()
            && project is not null
            && task is not null
            && project.Status is not (ProjectStatus.Closed or ProjectStatus.Cancelled)
            && user?.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId
            && WorksOn(userId, project, task)
            && await _authorizationService.AuthorizeAsync(user, TimeTrackerPermissions.TrackOwnTime)
            && await _access.CanViewAsync(user, project, cancellationToken);

    /// <summary>
    /// Returns whether a person may log time on a project as a whole, on no one task: they manage it or are on its team,
    /// by the same rules as for its tasks.
    /// </summary>
    public async Task<bool> CanLogAsync(ClaimsPrincipal user, Project project, CancellationToken cancellationToken = default)
        => _stages.Any()
            && project is not null
            && project.Status is not (ProjectStatus.Closed or ProjectStatus.Cancelled)
            && user?.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId
            && IsOn(userId, project)
            && await _authorizationService.AuthorizeAsync(user, TimeTrackerPermissions.TrackOwnTime)
            && await _access.CanViewAsync(user, project, cancellationToken);

    private static bool WorksOn(string userId, Project project, ProjectTask task)
        => string.Equals(task.AssigneeUserId, userId, StringComparison.Ordinal)
            || IsOn(userId, project);

    private static bool IsOn(string userId, Project project)
        => string.Equals(project.ManagerUserId, userId, StringComparison.Ordinal)
            || (project.Team ?? []).Any(member => string.Equals(member.UserId, userId, StringComparison.Ordinal));
}
