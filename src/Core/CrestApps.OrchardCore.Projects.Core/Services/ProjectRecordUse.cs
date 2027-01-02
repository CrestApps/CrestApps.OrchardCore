using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.Projects.Services;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// Tells whether a project or a task is still used outside the project: by costs that count toward it, or by another
/// module's records.
/// </summary>
public sealed class ProjectRecordUse
{
    private readonly IEnumerable<IProjectCostSource> _costSources;
    private readonly IEnumerable<IProjectUsage> _usages;

    /// <summary>
    /// Initializes a new instance of the <see cref="ProjectRecordUse"/> class.
    /// </summary>
    /// <param name="costSources">The sources of project costs.</param>
    /// <param name="usages">What other modules keep that points to a project or a task.</param>
    public ProjectRecordUse(
        IEnumerable<IProjectCostSource> costSources,
        IEnumerable<IProjectUsage> usages)
    {
        _costSources = costSources;
        _usages = usages;
    }

    /// <summary>
    /// Tells whether a cost source counts a cost of a task, such as its approved time.
    /// </summary>
    /// <param name="project">The task's project.</param>
    /// <param name="taskId">The task.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns><see langword="true"/> when the task has costs.</returns>
    public async Task<bool> HasCostsAsync(Project project, string taskId, CancellationToken cancellationToken = default)
    {
        foreach (var source in _costSources)
        {
            if ((await source.GetCostsAsync(project, [taskId], cancellationToken))?.Any(cost => string.Equals(cost.TaskId, taskId, StringComparison.Ordinal)) == true)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Finds why another module's records still point to a project or a task.
    /// </summary>
    /// <param name="record">The project or the task.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The reason, or <see langword="null"/> when nothing points to it.</returns>
    public async Task<string> FindUsageAsync(RecordRef record, CancellationToken cancellationToken = default)
    {
        foreach (var usage in _usages)
        {
            if (await usage.GetUsageAsync(record, cancellationToken) is { Length: > 0 } reason)
            {
                return reason;
            }
        }

        return null;
    }
}
