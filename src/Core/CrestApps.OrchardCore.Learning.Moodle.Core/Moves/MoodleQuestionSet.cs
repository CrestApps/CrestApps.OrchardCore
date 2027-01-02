namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The questions of a section with their answers.
/// </summary>
/// <param name="Section">The section.</param>
/// <param name="Questions">Its questions.</param>
public sealed record MoodleQuestionSet(IMoodleMappingSection Section, IReadOnlyList<MoodleMappingQuestion> Questions);
