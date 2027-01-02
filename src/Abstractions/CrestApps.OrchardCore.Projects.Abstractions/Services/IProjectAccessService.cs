using System.Security.Claims;
using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Says which projects a user may see and change (plan M11 I): every project with <c>ViewAllProjects</c>, else the
/// projects the user manages or is on the team of with <c>ViewOwnProjects</c>. Every list, data set, board, record
/// source, timeline and attachment check goes through it.
/// </summary>
public interface IProjectAccessService
{
    /// <summary>
    /// Gets the projects a user may see.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The scope, or <see langword="null"/> when the user may see no project.</returns>
    Task<ProjectScope> GetScopeAsync(ClaimsPrincipal user, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a user may see a project.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="project">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanViewAsync(ClaimsPrincipal user, Project project, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a user may change a project and its tasks: they may see it and manage projects, or they manage it.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="project">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanEditAsync(ClaimsPrincipal user, Project project, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets whether a user may see a project's money: budget amounts, costs and actuals.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="project">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Whether they may.</returns>
    Task<bool> CanViewFinancialsAsync(ClaimsPrincipal user, Project project, CancellationToken cancellationToken = default);
}
