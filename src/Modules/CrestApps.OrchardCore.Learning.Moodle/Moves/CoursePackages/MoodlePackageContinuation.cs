namespace CrestApps.OrchardCore.Learning.Moodle.Moves.CoursePackages;

/// <summary>
/// What happens when a person opens a package again after the move.
/// </summary>
internal enum MoodlePackageContinuation
{
    /// <summary>
    /// The last attempt was finished, so the next begins at the start.
    /// </summary>
    Finished,

    /// <summary>
    /// They go on where they stopped.
    /// </summary>
    GoesOn,

    /// <summary>
    /// They had not finished, and begin at the start.
    /// </summary>
    BeginsAnew,
}
