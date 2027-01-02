namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Reports;

/// <summary>
/// The records of one course in a report.
/// </summary>
/// <param name="CourseId">The course in Moodle.</param>
/// <param name="Title">Its name.</param>
/// <param name="Counts">How its records ended.</param>
public sealed record MoodleReportCourse(string CourseId, string Title, MoodleReportCounts Counts);
