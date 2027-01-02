namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Competencies;

/// <summary>
/// A competency of a Moodle site.
/// </summary>
/// <param name="Name">Its name.</param>
/// <param name="Framework">The name of its framework, which becomes the category.</param>
/// <param name="Parent">The name of the competency it is part of, or <see langword="null"/>.</param>
internal sealed record MoodleCompetencyInfo(string Name, string Framework, string Parent);
