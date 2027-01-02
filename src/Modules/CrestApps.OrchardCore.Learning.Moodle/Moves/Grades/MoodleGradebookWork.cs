namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Grades;

/// <summary>
/// How a course is graded, and where that is written.
/// </summary>
/// <param name="Plan">The weights and the categories.</param>
/// <param name="Items">The course item of each graded item of Moodle.</param>
internal sealed record MoodleGradebookWork(MoodleGradePlan Plan, IReadOnlyDictionary<string, string> Items);
