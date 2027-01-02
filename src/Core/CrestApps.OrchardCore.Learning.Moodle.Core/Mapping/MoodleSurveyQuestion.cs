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

    /// <summary>
    /// Gets the id of the question in Moodle, or <see langword="null"/> for the one question of a choice.
    /// </summary>
    public string SourceId { get; init; }

    /// <summary>
    /// Gets what an answer in Moodle has for each of <see cref="Options"/>, in the same order: the place of the option in
    /// a feedback, its id in a choice.
    /// </summary>
    public IReadOnlyList<string> OptionSources { get; init; } = [];
}
