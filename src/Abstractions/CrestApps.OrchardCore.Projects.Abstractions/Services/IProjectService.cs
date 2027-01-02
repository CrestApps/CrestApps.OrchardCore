using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// The commands of a project: create, change status, capture a baseline, close. Each runs under the project's lock.
/// </summary>
public interface IProjectService
{
    /// <summary>
    /// Finds a project.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or <see langword="null"/>.</returns>
    Task<Project> FindAsync(string projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the projects a scope lets a user see, newest first.
    /// </summary>
    /// <param name="scope">The scope, from <see cref="IProjectAccessService.GetScopeAsync"/>.</param>
    /// <param name="query">The filter and page.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The projects and how many match.</returns>
    Task<(IReadOnlyList<Project> Projects, int Count)> ListAsync(ProjectScope scope, ProjectListQuery query, CancellationToken cancellationToken = default);

    /// <summary>
    /// Creates a project: gives it its number and checks its rules.
    /// </summary>
    /// <param name="project">The new project, from <c>NewAsync</c> of its manager.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    Task<ProjectResult<Project>> CreateAsync(Project project, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes a project's own values (name, dates, team, health...) under its lock, on a copy read fresh from the
    /// database, and saves it only when its rules pass. The status keeps its value: it changes through
    /// <see cref="ChangeStatusAsync"/> and <see cref="CloseAsync"/>.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="change">The change, made on the fresh copy.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    Task<ProjectResult<Project>> UpdateAsync(string projectId, Func<Project, Task> change, CancellationToken cancellationToken = default);

    /// <summary>
    /// Changes a project's own values and moves it to a status, saved together: a refused value or a refused move saves
    /// nothing. The move takes the rules of <see cref="ChangeStatusAsync"/> and <see cref="CloseAsync"/>, checked on the
    /// changed values.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="change">The change, made on the fresh copy.</param>
    /// <param name="status">The new status, or <see langword="null"/> to keep it.</param>
    /// <param name="closeOverrideReason">Why the project closes despite its blockers, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    Task<ProjectResult<Project>> UpdateAsync(string projectId, Func<Project, Task> change, ProjectStatus? status, string closeOverrideReason, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a project to a status its life cycle allows. Closing goes through <see cref="CloseAsync"/>.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="status">The new status.</param>
    /// <param name="actor">Who changes it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    Task<ProjectResult<Project>> ChangeStatusAsync(string projectId, ProjectStatus status, string actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists what keeps a project from closing: open tasks and what the close checks find.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The blockers, empty when it can close.</returns>
    Task<IReadOnlyList<ProjectCloseBlocker>> GetCloseBlockersAsync(string projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Closes a completed project. Blockers refuse it unless a reason overrides them; the reason is kept.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="overrideReason">Why the project closes despite its blockers, or <see langword="null"/>.</param>
    /// <param name="actor">Who closes it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    Task<ProjectResult<Project>> CloseAsync(string projectId, string overrideReason, string actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Captures a baseline of a project's schedule, effort and budget; at most
    /// <see cref="ProjectsConstants.MaxBaselines"/> are kept.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="name">The baseline's name, or <see langword="null"/> to number it.</param>
    /// <param name="actor">Who captures it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The project, or why it was refused.</returns>
    Task<ProjectResult<Project>> CaptureBaselineAsync(string projectId, string name, string actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a project still in planning, or cancelled, with its tasks and change orders, under the project's lock. A
    /// project whose tasks have costs, such as approved time, or that is in use itself or by a task
    /// (<see cref="IProjectUsage"/>), such as by time logged on it, is kept.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why it was refused, empty when it was deleted.</returns>
    Task<IReadOnlyList<string>> DeleteAsync(string projectId, CancellationToken cancellationToken = default);
}
