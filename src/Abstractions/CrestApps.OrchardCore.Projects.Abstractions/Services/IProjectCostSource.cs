using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Gives the actual costs of a project's work from a module that records them: Time Tracker gives approved time at
/// cost, Expenses approved expenses, Inventory parts used. The budget service adds them up. Register one with
/// <c>services.AddProjectCostSource&lt;T&gt;()</c>.
/// </summary>
public interface IProjectCostSource
{
    /// <summary>
    /// Gets the costs of a project.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="taskIds">The ids of the project's tasks, for sources that record costs on tasks.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The costs.</returns>
    Task<IReadOnlyList<ProjectCost>> GetCostsAsync(Project project, IReadOnlyCollection<string> taskIds, CancellationToken cancellationToken = default);
}
