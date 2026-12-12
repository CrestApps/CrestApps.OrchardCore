namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// How time logged on a project task is recorded in Time Tracker: its source is
/// <see cref="ProjectsConstants.TimeSource"/> and its source ref names the task.
/// </summary>
public static class ProjectTime
{
    private const string Prefix = ProjectsConstants.RecordKinds.ProjectTask + ":";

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
}
