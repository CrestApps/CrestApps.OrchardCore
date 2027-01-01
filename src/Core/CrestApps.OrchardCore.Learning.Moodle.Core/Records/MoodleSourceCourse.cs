namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// A course a source has the content of.
/// </summary>
/// <param name="Id">The id of the course in Moodle.</param>
/// <param name="ShortName">The short name.</param>
/// <param name="FullName">The full name.</param>
/// <param name="TakenUtc">When the content was taken from Moodle, in UTC.</param>
/// <param name="People">Whether its people came with it.</param>
public sealed record MoodleSourceCourse(string Id, string ShortName, string FullName, DateTime? TakenUtc, MoodleCoursePeople People);
