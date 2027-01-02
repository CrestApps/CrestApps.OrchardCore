using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// The commands of a project task. A task of a closed or cancelled project can't be added or changed.
/// </summary>
public interface IProjectTaskService
{
    /// <summary>
    /// Finds a task.
    /// </summary>
    /// <param name="taskId">The task.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The task, or <see langword="null"/>.</returns>
    Task<ProjectTask> FindAsync(string taskId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Lists the tasks of a project, in their order.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The tasks.</returns>
    Task<IReadOnlyList<ProjectTask>> GetForProjectAsync(string projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a task to a project: numbers it and checks it.
    /// </summary>
    /// <param name="task">The new task.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The task, or why it was refused.</returns>
    Task<ProjectResult<ProjectTask>> CreateAsync(ProjectTask task, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves a changed task after checking it.
    /// </summary>
    /// <param name="task">The task.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The task, or why it was refused.</returns>
    Task<ProjectResult<ProjectTask>> UpdateAsync(ProjectTask task, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves a task to a status.
    /// </summary>
    /// <param name="taskId">The task.</param>
    /// <param name="status">The new status.</param>
    /// <param name="actor">Who changes it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The task, or why it was refused.</returns>
    Task<ProjectResult<ProjectTask>> SetStatusAsync(string taskId, ProjectTaskStatus status, string actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Marks a milestone achieved: it is completed, and its observers are told (once).
    /// </summary>
    /// <param name="taskId">The milestone.</param>
    /// <param name="actor">Who achieved it.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The milestone, or why it was refused.</returns>
    Task<ProjectResult<ProjectTask>> AchieveMilestoneAsync(string taskId, string actor, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes a task, and the dependencies on it. A task with costs, or in use (<see cref="IProjectUsage"/>), such as by
    /// time logged on it, is kept: it is cancelled instead.
    /// </summary>
    /// <param name="taskId">The task.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>Why it was refused, empty when it was deleted.</returns>
    Task<IReadOnlyList<string>> DeleteAsync(string taskId, CancellationToken cancellationToken = default);
}
