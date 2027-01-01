namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// The answers a run would use.
/// </summary>
public sealed class MoodleResolvedAnswers
{
    /// <summary>
    /// Gets the version of the saved answers, or zero when there are none.
    /// </summary>
    public int Version { get; init; }

    /// <summary>
    /// Gets the questions.
    /// </summary>
    public IReadOnlyList<MoodleQuestionSet> Sections { get; init; } = [];

    /// <summary>
    /// Gets the answers people saved.
    /// </summary>
    public MoodleAnswers Saved { get; init; } = new();

    /// <summary>
    /// Gets the saved answers, with the proposed one for each question nobody answered.
    /// </summary>
    public MoodleAnswers Answers { get; init; } = new();

    /// <summary>
    /// Gets the questions that have no answer and no proposed one either.
    /// </summary>
    public IReadOnlyList<MoodleMappingQuestion> Unanswered { get; init; } = [];
}
