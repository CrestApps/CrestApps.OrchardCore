namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Cohorts;

/// <summary>
/// The questions about cohorts and course groups and what can be answered.
/// </summary>
internal static class MoodleCohortAnswers
{
    /// <summary>
    /// What to do with a cohort when one here has its name.
    /// </summary>
    public const string SameName = "cohorts:same-name";

    /// <summary>
    /// The people join the cohort here.
    /// </summary>
    public const string Match = "match";

    /// <summary>
    /// Another cohort is made, with a number.
    /// </summary>
    public const string New = "new";

    /// <summary>
    /// What to do with the groups of courses.
    /// </summary>
    public const string Groups = "groups";

    /// <summary>
    /// Every group becomes a cohort.
    /// </summary>
    public const string Cohort = "cohort";

    /// <summary>
    /// Groups are left out.
    /// </summary>
    public const string None = "none";
}
