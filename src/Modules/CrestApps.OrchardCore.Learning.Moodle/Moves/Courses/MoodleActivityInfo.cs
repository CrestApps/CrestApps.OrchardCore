namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Courses;

/// <summary>
/// An activity of a source.
/// </summary>
/// <param name="CourseId">The course in Moodle.</param>
/// <param name="Type">The kind of activity, such as <c>quiz</c>.</param>
/// <param name="Name">Its name.</param>
/// <param name="IsHidden">Whether learners cannot see it in Moodle.</param>
internal sealed record MoodleActivityInfo(string CourseId, string Type, string Name, bool IsHidden);
