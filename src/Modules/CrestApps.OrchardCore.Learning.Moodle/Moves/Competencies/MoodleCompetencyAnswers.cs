namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// The questions about competencies and learning plans and what can be answered.
/// </summary>
internal static class MoodleCompetencyAnswers
{
    /// <summary>
    /// Whether competencies are brought.
    /// </summary>
    public const string Competencies = "competencies";

    /// <summary>
    /// The level a person gets who is proficient in Moodle.
    /// </summary>
    public const string Level = "competencies:level";

    /// <summary>
    /// Which competencies completing a course gives here.
    /// </summary>
    public const string Courses = "competencies:courses";

    /// <summary>
    /// Whether the templates of learning plans are brought.
    /// </summary>
    public const string Plans = "plans";

    /// <summary>
    /// They are brought.
    /// </summary>
    public const string Bring = "bring";

    /// <summary>
    /// They are left out.
    /// </summary>
    public const string None = "none";

    /// <summary>
    /// The competencies Moodle itself counts as reached when the course is completed.
    /// </summary>
    public const string Complete = "complete";

    /// <summary>
    /// Every competency linked to the course.
    /// </summary>
    public const string All = "all";
}
