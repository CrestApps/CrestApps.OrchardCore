using CrestApps.OrchardCore.Projects.Models;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Projects.Services;

/// <summary>
/// What saving a project's editor did.
/// </summary>
public sealed class ProjectSaveResult
{
    /// <summary>
    /// Gets a value indicating whether the project could be changed; otherwise someone else is changing it.
    /// </summary>
    public bool Locked { get; init; }

    /// <summary>
    /// Gets the project, or <see langword="null"/> when it's gone.
    /// </summary>
    public Project Project { get; init; }

    /// <summary>
    /// Gets the editor, with what was posted and its errors.
    /// </summary>
    public IShape Editor { get; init; }

    /// <summary>
    /// Gets what the schedule came to once the project was saved, or <see langword="null"/> when it wasn't.
    /// </summary>
    public ProjectScheduleOutcome Schedule { get; init; }
}
