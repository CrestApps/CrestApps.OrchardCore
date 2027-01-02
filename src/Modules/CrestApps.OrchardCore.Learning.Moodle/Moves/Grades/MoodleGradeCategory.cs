namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// A group of grades of a Moodle course, or the course itself when it has no parent.
/// </summary>
/// <param name="Id">The category in Moodle.</param>
/// <param name="ParentId">The category it is in, or <see langword="null"/>.</param>
/// <param name="Name">The name.</param>
/// <param name="Method">How Moodle works out its grade, one of <see cref="MoodleGradeMethods"/>.</param>
/// <param name="DropLowest">How many of the lowest grades are left out.</param>
/// <param name="KeepHighest">How many of the highest grades count, or 0 for all.</param>
internal sealed record MoodleGradeCategory(string Id, string ParentId, string Name, int Method, int DropLowest, int KeepHighest);
