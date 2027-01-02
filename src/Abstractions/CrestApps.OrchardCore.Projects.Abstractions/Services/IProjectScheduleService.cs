using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Works out a project's schedule from its tasks and saves the tasks whose dates changed, under the project's lock.
/// </summary>
public interface IProjectScheduleService
{
    /// <summary>
    /// Recalculates a project's schedule: dates, slack, critical path and phase rollups. A cycle is refused and nothing
    /// changes.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>What changed, or why nothing could.</returns>
    Task<ProjectScheduleOutcome> RecalculateAsync(string projectId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Builds the network of a project and its tasks, as the scheduler reads it.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="tasks">Its tasks.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The network.</returns>
    Task<ScheduleNetwork> BuildNetworkAsync(Project project, IReadOnlyList<ProjectTask> tasks, CancellationToken cancellationToken = default);
}
