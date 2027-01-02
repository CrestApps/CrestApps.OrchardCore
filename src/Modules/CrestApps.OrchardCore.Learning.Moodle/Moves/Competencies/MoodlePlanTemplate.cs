namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// The competencies of a template of learning plans, each with the courses linked to it.
/// </summary>
/// <param name="Name">The name of the template.</param>
/// <param name="Sets">The competencies in their order.</param>
internal sealed record MoodlePlanTemplate(string Name, IReadOnlyList<(string Competency, IReadOnlyList<string> CourseIds)> Sets)
{
    /// <summary>
    /// Gets a value indicating whether any course is linked to it.
    /// </summary>
    public bool HasCourses => Sets.Any(set => set.CourseIds.Count > 0);
}
