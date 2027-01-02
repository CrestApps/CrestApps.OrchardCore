namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// How far the course grades of Moodle are from what this site works out from the same scores.
/// </summary>
/// <param name="People">How many people have another grade.</param>
/// <param name="Largest">The largest difference, in percentage points.</param>
/// <param name="Overridden">How many of them have a course grade a teacher set by hand.</param>
/// <param name="Missing">How many of them miss a score, which counts as 0 here and not at all in Moodle.</param>
internal sealed record MoodleGradeDifference(int People, decimal Largest, int Overridden, int Missing);
