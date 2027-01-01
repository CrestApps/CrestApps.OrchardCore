namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// The questions about courses and what can be answered.
/// </summary>
internal static class MoodleCourseAnswers
{
    /// <summary>
    /// Under which category the ones of Moodle go.
    /// </summary>
    public const string ParentCategory = "category:parent";

    /// <summary>
    /// The top level.
    /// </summary>
    public const string Top = "top";

    /// <summary>
    /// Which courses are published at the end.
    /// </summary>
    public const string Publish = "courses:publish";

    /// <summary>
    /// Those of which every activity came along.
    /// </summary>
    public const string Complete = "complete";

    /// <summary>
    /// All that are visible in Moodle.
    /// </summary>
    public const string Visible = "visible";

    /// <summary>
    /// None.
    /// </summary>
    public const string None = "none";

    /// <summary>
    /// Starts the question about a kind of activity the site has no item for.
    /// </summary>
    public const string ActivityPrefix = "activity:";

    /// <summary>
    /// The course is published without the activity.
    /// </summary>
    public const string Leave = "leave";

    /// <summary>
    /// The course stays a draft.
    /// </summary>
    public const string Draft = "draft";
}
