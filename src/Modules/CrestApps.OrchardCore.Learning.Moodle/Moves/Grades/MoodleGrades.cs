using CrestApps.OrchardCore.Learning.Moodle.Core.Records;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// Reads the rows of <c>grade_grades</c>.
/// </summary>
internal static class MoodleGrades
{
    /// <summary>
    /// Gets the percentage of a grade, as Moodle shows it.
    /// </summary>
    /// <param name="item">What it is a grade for.</param>
    /// <param name="grade">The grade.</param>
    /// <returns>The percentage, or <see langword="null"/> when nothing was graded.</returns>
    public static decimal? GetPercent(MoodleGradeItem item, MoodleRecord grade)
    {
        if (!item.HasPoints)
        {
            return null;
        }

        // A total is out of the points that were graded for this person, which the grade keeps with it.
        return item.IsCourse || item.IsCategory
            ? MoodleGradeItem.ToPercent(grade.GetDecimal("finalgrade"), grade.GetDecimal("rawgrademin") ?? item.Minimum, grade.GetDecimal("rawgrademax") ?? item.Maximum)
            : MoodleGradeItem.ToPercent(grade.GetDecimal("finalgrade"), item.Minimum, item.Maximum);
    }

    /// <summary>
    /// Gets whether a teacher set the grade by hand over the one that was worked out. Moodle keeps when.
    /// </summary>
    /// <param name="grade">The grade.</param>
    /// <returns><see langword="true"/> if it is.</returns>
    public static bool IsOverridden(MoodleRecord grade)
        => grade.GetNumber("overridden") > 0;

    /// <summary>
    /// Gets whether the grade is left out of the totals.
    /// </summary>
    /// <param name="grade">The grade.</param>
    /// <returns><see langword="true"/> if it is.</returns>
    public static bool IsExcluded(MoodleRecord grade)
        => grade.GetNumber("excluded") > 0;
}
