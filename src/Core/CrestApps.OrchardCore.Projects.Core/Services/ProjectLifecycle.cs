using CrestApps.OrchardCore.Projects.Models;

namespace CrestApps.OrchardCore.Projects.Core.Services;

/// <summary>
/// The life cycle of a project.
/// </summary>
public static class ProjectLifecycle
{
    /// <summary>
    /// Gets whether a project may go from one status to another.
    /// </summary>
    /// <param name="from">The status now.</param>
    /// <param name="to">The status wanted.</param>
    /// <returns>Whether it may.</returns>
    public static bool CanMove(ProjectStatus from, ProjectStatus to)
        => (from, to) switch
        {
            (ProjectStatus.Planning, ProjectStatus.Active) => true,
            (ProjectStatus.Active, ProjectStatus.OnHold) => true,
            (ProjectStatus.OnHold, ProjectStatus.Active) => true,
            (ProjectStatus.Active, ProjectStatus.Completed) => true,
            (ProjectStatus.Completed, ProjectStatus.Active) => true,
            (ProjectStatus.Completed, ProjectStatus.Closed) => true,
            (ProjectStatus.Planning or ProjectStatus.Active or ProjectStatus.OnHold, ProjectStatus.Cancelled) => true,
            _ => false,
        };

    /// <summary>
    /// Gets whether the tasks of a project in a status may still change.
    /// </summary>
    /// <param name="status">The project's status.</param>
    /// <returns>Whether they may.</returns>
    public static bool IsOpen(ProjectStatus status)
        => status is not (ProjectStatus.Closed or ProjectStatus.Cancelled);

    /// <summary>
    /// Gets the statuses a project may move to from one, closing included.
    /// </summary>
    /// <param name="from">The status now.</param>
    /// <returns>The statuses.</returns>
    public static IReadOnlyList<ProjectStatus> Next(ProjectStatus from)
        => [.. Enum.GetValues<ProjectStatus>().Where(to => CanMove(from, to))];
}
