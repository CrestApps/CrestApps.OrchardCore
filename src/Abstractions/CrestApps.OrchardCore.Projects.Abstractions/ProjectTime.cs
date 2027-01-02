namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// How time logged on a project is recorded in Time Tracker: its source is
/// <see cref="ProjectsConstants.TimeSource"/> and its source ref names the task, or the project when the work was on
/// none of its tasks.
/// </summary>
public static class ProjectTime
{
    private const string Prefix = ProjectsConstants.RecordKinds.ProjectTask + ":";
    private const string ProjectPrefix = ProjectsConstants.RecordKinds.Project + ":";

    /// <summary>
    /// Gets the source ref of time logged on a task, such as <c>ProjectTask:4x7...</c>.
    /// </summary>
    /// <param name="taskId">The task.</param>
    /// <returns>The source ref.</returns>
    public static string SourceRefOf(string taskId)
        => Prefix + taskId;

    /// <summary>
    /// Gets the task a time entry's source ref names.
    /// </summary>
    /// <param name="sourceRef">The source ref.</param>
    /// <returns>The task's id, or <see langword="null"/> when the ref doesn't name a task.</returns>
    public static string TaskIdOf(string sourceRef)
        => sourceRef is { Length: > 0 } && sourceRef.StartsWith(Prefix, StringComparison.Ordinal) && sourceRef.Length > Prefix.Length
            ? sourceRef[Prefix.Length..]
            : null;

    /// <summary>
    /// Gets the source ref of time logged on a project as a whole, such as <c>Project:4x7...</c>.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <returns>The source ref.</returns>
    public static string SourceRefOfProject(string projectId)
        => ProjectPrefix + projectId;

    /// <summary>
    /// Gets the project a time entry's source ref names, when the time was logged on none of its tasks.
    /// </summary>
    /// <param name="sourceRef">The source ref.</param>
    /// <returns>The project's id, or <see langword="null"/> when the ref doesn't name a project.</returns>
    public static string ProjectIdOf(string sourceRef)
        => sourceRef is { Length: > 0 } && sourceRef.StartsWith(ProjectPrefix, StringComparison.Ordinal) && sourceRef.Length > ProjectPrefix.Length
            ? sourceRef[ProjectPrefix.Length..]
            : null;

    /// <summary>
    /// The source references of all the time of a project: the project's own, and that of its tasks.
    /// </summary>
    /// <param name="projectId">The project.</param>
    /// <param name="taskIds">Its tasks.</param>
    /// <returns>The references.</returns>
    public static string[] SourceRefsOf(string projectId, IEnumerable<string> taskIds)
        => [SourceRefOfProject(projectId), .. (taskIds ?? []).Select(SourceRefOf)];
}
