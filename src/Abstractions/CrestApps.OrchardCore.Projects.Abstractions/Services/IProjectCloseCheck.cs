using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// Finds what keeps a project from closing (plan M11 D rule 6), such as time not approved yet or billable work not
/// invoiced. Register one with <c>services.AddProjectCloseCheck&lt;T&gt;()</c>.
/// </summary>
public interface IProjectCloseCheck
{
    /// <summary>
    /// Finds the blockers of a project.
    /// </summary>
    /// <param name="project">The project.</param>
    /// <param name="tasks">Its tasks.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The blockers, empty when this check finds none.</returns>
    Task<IReadOnlyList<ProjectCloseBlocker>> GetBlockersAsync(Project project, IReadOnlyList<ProjectTask> tasks, CancellationToken cancellationToken = default);
}
