using CrestApps.OrchardCore.Projects.Core.Services;
using CrestApps.OrchardCore.Projects.Models;
using CrestApps.OrchardCore.TimeTracker.Models;
using CrestApps.OrchardCore.TimeTracker.Services;

namespace CrestApps.OrchardCore.Projects.TimeTracking;

/// <summary>
/// Reads the projects of time entries.
/// </summary>
internal static class ProjectTimeEntries
{
    /// <summary>
    /// Lists the projects entries were logged on, themselves or a task of theirs.
    /// </summary>
    public static async Task<List<string>> ProjectIdsOfAsync(IEnumerable<TimeEntry> entries, ProjectTaskStore tasks, CancellationToken cancellationToken)
    {
        var refs = (entries ?? [])
            .Where(entry => string.Equals(entry.Source, ProjectsConstants.TimeSource, StringComparison.Ordinal))
            .Select(entry => entry.SourceRef)
            .ToList();
        var taskIds = refs.Select(ProjectTime.TaskIdOf).Where(taskId => taskId is not null).Distinct(StringComparer.Ordinal).ToList();
        var ofTasks = taskIds.Count == 0 ? [] : (await tasks.GetAsync(taskIds, cancellationToken)).Select(task => task.ProjectId);

        return [.. refs.Select(ProjectTime.ProjectIdOf).Concat(ofTasks).Where(projectId => !string.IsNullOrEmpty(projectId)).Distinct(StringComparer.Ordinal)];
    }

    /// <summary>
    /// Finds the project an entry was logged on, itself or a task of its, or <see langword="null"/> when it wasn't logged
    /// on one.
    /// </summary>
    public static async Task<Project> FindProjectAsync(TimeEntry entry, ProjectTaskStore tasks, ProjectStore projects, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);

        if (!string.Equals(entry.Source, ProjectsConstants.TimeSource, StringComparison.Ordinal))
        {
            return null;
        }

        var projectId = ProjectTime.ProjectIdOf(entry.SourceRef)
            ?? (ProjectTime.TaskIdOf(entry.SourceRef) is { } taskId ? (await tasks.FindByIdAsync(taskId, cancellationToken))?.ProjectId : null);

        return string.IsNullOrEmpty(projectId) ? null : await projects.FindByIdAsync(projectId, cancellationToken);
    }

    /// <summary>
    /// Gets the time entries of a project and its tasks.
    /// </summary>
    /// <param name="time">The time tracker, or <see langword="null"/> while its feature is off.</param>
    /// <param name="project">The project.</param>
    /// <param name="tasks">The project's tasks.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The entries.</returns>
    public static async Task<IReadOnlyList<TimeEntry>> GetProjectEntriesAsync(this ITimeTrackerService time, Project project, IEnumerable<ProjectTask> tasks, CancellationToken cancellationToken)
        => time is null
            ? []
            : await time.ListAsync(new TimeEntryQuery
            {
                Source = ProjectsConstants.TimeSource,
                SourceRefs = ProjectTime.SourceRefsOf(project.ItemId, (tasks ?? []).Select(task => task.ItemId)),
            }, cancellationToken);
}
