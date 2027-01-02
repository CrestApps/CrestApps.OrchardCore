namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// Something a person finishes by hand after a run.
/// </summary>
public sealed class MoodleTodo
{
    /// <summary>
    /// Gets or sets the kind of records it is about.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the code of the reason.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the course in Moodle, or <see langword="null"/> when it is about no course.
    /// </summary>
    public string CourseId { get; set; }

    /// <summary>
    /// Gets or sets the name of the course.
    /// </summary>
    public string CourseTitle { get; set; }

    /// <summary>
    /// Gets or sets how many records it is about.
    /// </summary>
    public long Count { get; set; }

    /// <summary>
    /// Gets or sets who said it is done, or <see langword="null"/> while it is not.
    /// </summary>
    public MoodleReviewMark Mark { get; set; }

    /// <summary>
    /// Gets what the mark of a person is kept under.
    /// </summary>
    public string Key => CreateKey(Kind, Code, CourseId);

    /// <summary>
    /// Makes the key of the mark of a person.
    /// </summary>
    /// <param name="kind">The kind of records.</param>
    /// <param name="code">The code of the reason.</param>
    /// <param name="courseId">The course in Moodle.</param>
    /// <returns>The key.</returns>
    public static string CreateKey(string kind, string code, string courseId)
        => $"{kind}|{code}|{courseId}";
}
