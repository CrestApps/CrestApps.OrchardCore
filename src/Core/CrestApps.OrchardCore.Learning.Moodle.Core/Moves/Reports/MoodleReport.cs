namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// What a run did, in numbers and reasons.
/// </summary>
public sealed class MoodleReport
{
    /// <summary>
    /// Gets or sets how the rows of Moodle ended.
    /// </summary>
    public MoodleReportCounts Counts { get; set; }

    /// <summary>
    /// Gets or sets the kinds of records, in the order of the run.
    /// </summary>
    public IReadOnlyList<MoodleReportKind> Kinds { get; set; } = [];

    /// <summary>
    /// Gets or sets the reasons, the most frequent first.
    /// </summary>
    public IReadOnlyList<MoodleReportReason> Reasons { get; set; } = [];

    /// <summary>
    /// Gets or sets the courses by name.
    /// </summary>
    public IReadOnlyList<MoodleReportCourse> Courses { get; set; } = [];

    /// <summary>
    /// Gets or sets what people finish by hand.
    /// </summary>
    public IReadOnlyList<MoodleTodoGroup> Todos { get; set; } = [];
}
