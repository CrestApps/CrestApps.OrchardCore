using CrestApps.OrchardCore.ContentTransfer.Ledger;
using CrestApps.OrchardCore.Learning.Models;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// How a course of Moodle is graded here.
/// </summary>
internal sealed class MoodleGradePlan
{
    /// <summary>
    /// Gets the categories of the course.
    /// </summary>
    public IList<GradeCategory> Categories { get; } = [];

    /// <summary>
    /// Gets the weight and the category of each item that is graded, by its id in Moodle.
    /// </summary>
    public IDictionary<string, (decimal Weight, string CategoryId)> Items { get; } = new Dictionary<string, (decimal Weight, string CategoryId)>(StringComparer.Ordinal);

    /// <summary>
    /// Gets what Moodle does and this site does not.
    /// </summary>
    public IList<ImportReason> Gaps { get; } = [];
}
