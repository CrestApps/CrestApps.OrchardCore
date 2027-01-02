namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Roles;

/// <summary>
/// A person to put on the staff of a course.
/// </summary>
/// <param name="MoodleCourseId">The course in Moodle.</param>
/// <param name="CourseId">The course here.</param>
/// <param name="UserId">The user.</param>
/// <param name="Role">The role in the course.</param>
/// <param name="Before">The role an earlier run gave instead, or <see langword="null"/>.</param>
internal sealed record MoodleStaffChange(string MoodleCourseId, string CourseId, string UserId, string Role, string Before);
