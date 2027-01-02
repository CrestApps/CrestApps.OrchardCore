namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// The questions about grades and what can be answered.
/// </summary>
internal static class MoodleGradeAnswers
{
    /// <summary>
    /// What becomes of the grades teachers added without an activity.
    /// </summary>
    public const string Manual = "grades:manual";

    /// <summary>
    /// Each becomes coursework a teacher signs off.
    /// </summary>
    public const string SignOff = "signoff";

    /// <summary>
    /// They are left out. The final grades still have them.
    /// </summary>
    public const string Leave = "leave";
}
