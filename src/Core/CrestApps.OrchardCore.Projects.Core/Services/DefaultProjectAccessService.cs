using System.Security.Claims;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using Microsoft.AspNetCore.Authorization;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// The projects a user may see and change: every project with <see cref="ProjectsPermissions.ViewAllProjects"/>, else
/// the projects they manage or are on the team of with <see cref="ProjectsPermissions.ViewOwnProjects"/> (which
/// <see cref="ProjectsPermissions.ManageProjects"/> implies). Changing a project takes
/// <see cref="ProjectsPermissions.ManageProjects"/>, or being its manager.
/// </summary>
public sealed class DefaultProjectAccessService : IProjectAccessService
{
    private readonly IAuthorizationService _authorizationService;
    private readonly ProjectStore _projects;

    /// <summary>
    /// Initializes a new instance of the <see cref="DefaultProjectAccessService"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="projects">The project store.</param>
    public DefaultProjectAccessService(IAuthorizationService authorizationService, ProjectStore projects)
    {
        _authorizationService = authorizationService;
        _projects = projects;
    }

    /// <inheritdoc/>
    public async Task<ProjectScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        if (user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var userId = user.FindFirstValue(ClaimTypes.NameIdentifier);

        if (await _authorizationService.AuthorizeAsync(user, ProjectsPermissions.ViewAllProjects))
        {
            return new ProjectScope { All = true, UserId = userId };
        }

        if (string.IsNullOrEmpty(userId) || !await _authorizationService.AuthorizeAsync(user, ProjectsPermissions.ViewOwnProjects))
        {
            return null;
        }

        return new ProjectScope
        {
            UserId = userId,
            ProjectIds = await _projects.ListMemberProjectIdsAsync(userId, cancellationToken),
        };
    }

    /// <inheritdoc/>
    public async Task<bool> CanViewAsync(ClaimsPrincipal user, Project project, CancellationToken cancellationToken = default)
    {
        if (project is null || user?.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        if (await _authorizationService.AuthorizeAsync(user, ProjectsPermissions.ViewAllProjects))
        {
            return true;
        }

        return IsMember(user, project) && await _authorizationService.AuthorizeAsync(user, ProjectsPermissions.ViewOwnProjects);
    }

    /// <inheritdoc/>
    public async Task<bool> CanEditAsync(ClaimsPrincipal user, Project project, CancellationToken cancellationToken = default)
    {
        if (!await CanViewAsync(user, project, cancellationToken))
        {
            return false;
        }

        return IsManager(user, project) || await _authorizationService.AuthorizeAsync(user, ProjectsPermissions.ManageProjects);
    }

    /// <inheritdoc/>
    public async Task<bool> CanViewFinancialsAsync(ClaimsPrincipal user, Project project, CancellationToken cancellationToken = default)
        => await CanViewAsync(user, project, cancellationToken)
            && await _authorizationService.AuthorizeAsync(user, ProjectsPermissions.ViewProjectFinancials);

    private static bool IsManager(ClaimsPrincipal user, Project project)
        => user.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId
            && string.Equals(project.ManagerUserId, userId, StringComparison.Ordinal);

    private static bool IsMember(ClaimsPrincipal user, Project project)
        => user.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId
            && (string.Equals(project.ManagerUserId, userId, StringComparison.Ordinal)
                || (project.Team ?? []).Any(member => string.Equals(member.UserId, userId, StringComparison.Ordinal)));
}
