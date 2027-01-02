using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Reads a project's budget against its actuals from every cost source, and tells observers when a threshold is
/// reached.
/// </summary>
public interface IProjectBudgetService
{
    /// <summary>
    /// Gets a project's budget, actuals and forecast.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The summary.</returns>
    Task<ProjectBudgetSummary> GetSummaryAsync(Project project, CancellationToken cancellationToken = default);

    /// <summary>
    /// Tells the observers of each budget threshold the project's actuals reached since the last check, once each.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The thresholds newly reached, in percent.</returns>
    Task<IReadOnlyList<int>> CheckThresholdsAsync(string projectId, CancellationToken cancellationToken = default);
}
