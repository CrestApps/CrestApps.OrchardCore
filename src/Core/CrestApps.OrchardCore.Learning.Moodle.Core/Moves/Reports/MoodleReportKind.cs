namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// The records of one kind in a report.
/// </summary>
/// <param name="Kind">The kind.</param>
/// <param name="Title">Its name for people.</param>
/// <param name="IsFromMoodle">Whether the records are rows of Moodle, and not work the run did with them here.</param>
/// <param name="Counts">How they ended.</param>
public sealed record MoodleReportKind(string Kind, string Title, bool IsFromMoodle, MoodleReportCounts Counts);
