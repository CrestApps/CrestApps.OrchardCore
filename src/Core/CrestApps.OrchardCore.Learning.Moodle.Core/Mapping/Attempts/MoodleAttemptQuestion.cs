namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// One question of a quiz attempt, as the learner left it and as it was graded.
/// </summary>
public sealed class MoodleAttemptQuestion
{
    /// <summary>
    /// Gets or sets the place of the question in the attempt, from 1.
    /// </summary>
    public int Slot { get; set; }

    /// <summary>
    /// Gets or sets the id of the version of the question that was asked.
    /// </summary>
    public string QuestionId { get; set; }

    /// <summary>
    /// Gets or sets the question as readable text.
    /// </summary>
    public string Question { get; set; }

    /// <summary>
    /// Gets or sets the answer as readable text, or <see langword="null"/> when there was none.
    /// </summary>
    public string Answer { get; set; }

    /// <summary>
    /// Gets or sets the right answer as readable text, or <see langword="null"/> when the question has none.
    /// </summary>
    public string RightAnswer { get; set; }

    /// <summary>
    /// Gets or sets the points given, or <see langword="null"/> when it was not graded.
    /// </summary>
    public decimal? Points { get; set; }

    /// <summary>
    /// Gets or sets the most points possible. It is 0 for a text that asks nothing.
    /// </summary>
    public decimal MaxPoints { get; set; }

    /// <summary>
    /// Gets or sets whether somebody still has to grade the answer.
    /// </summary>
    public bool NeedsGrading { get; set; }

    /// <summary>
    /// Gets or sets whether a person gave the points.
    /// </summary>
    public bool IsGradedByHand { get; set; }

    /// <summary>
    /// Gets or sets the comment of the grader as readable text.
    /// </summary>
    public string Comment { get; set; }

    /// <summary>
    /// Gets or sets when the answer was given last.
    /// </summary>
    public DateTime? AnsweredUtc { get; set; }

    /// <summary>
    /// Gets or sets how the question was set up when the attempt began, such as the order of its choices.
    /// </summary>
    public IReadOnlyDictionary<string, string> Setup { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets or sets the last answer as the question type stores it. It is empty when there was none.
    /// </summary>
    public IReadOnlyDictionary<string, string> Response { get; set; } = new Dictionary<string, string>();

    /// <summary>
    /// Gets whether the learner answered. An attempt that isn't finished has answers without a readable text.
    /// </summary>
    public bool IsAnswered
        => Answer is not null || Response.Any(value => !string.IsNullOrWhiteSpace(value.Value) && value.Value != "-1" && (value.Key == "answer" || value.Value != "0"));
}
