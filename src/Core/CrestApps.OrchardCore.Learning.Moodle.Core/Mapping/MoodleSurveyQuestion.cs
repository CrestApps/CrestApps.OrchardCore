namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// A question of a Moodle feedback or choice.
/// </summary>
/// <param name="Text">The question.</param>
/// <param name="Kind">The kind.</param>
/// <param name="Options">The options of a choice.</param>
/// <param name="Required">Whether it must be answered.</param>
public sealed record MoodleSurveyQuestion(string Text, MoodleSurveyQuestionKind Kind, IReadOnlyList<string> Options, bool Required)
{
    /// <summary>
    /// Gets the smallest number a number question takes, or <see langword="null"/>.
    /// </summary>
    public decimal? Min { get; init; }

    /// <summary>
    /// Gets the largest number a number question takes, or <see langword="null"/>.
    /// </summary>
    public decimal? Max { get; init; }
}
