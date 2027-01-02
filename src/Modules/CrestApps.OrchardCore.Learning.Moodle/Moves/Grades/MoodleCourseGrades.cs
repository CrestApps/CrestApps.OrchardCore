namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// The grades of a person in a course of Moodle, as percentages.
/// </summary>
internal sealed class MoodleCourseGrades
{
    /// <summary>
    /// Gets or sets the grade of the course.
    /// </summary>
    public decimal? Course { get; set; }

    /// <summary>
    /// Gets or sets whether a teacher set the grade of the course by hand.
    /// </summary>
    public bool IsOverridden { get; set; }

    /// <summary>
    /// Gets the grade of each item, by its id in Moodle.
    /// </summary>
    public Dictionary<string, decimal> Items { get; } = new(StringComparer.Ordinal);
}
