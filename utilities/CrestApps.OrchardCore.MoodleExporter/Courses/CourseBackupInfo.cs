namespace CrestApps.OrchardCore.MoodleExporter.Courses;

/// <summary>
/// What a course backup says about itself.
/// </summary>
/// <param name="CourseId">The course.</param>
/// <param name="SiteHash">The hash of the identifier of its Moodle.</param>
/// <param name="MadeUtc">When it was made, in UTC.</param>
internal sealed record CourseBackupInfo(string CourseId, string SiteHash, DateTime MadeUtc);
