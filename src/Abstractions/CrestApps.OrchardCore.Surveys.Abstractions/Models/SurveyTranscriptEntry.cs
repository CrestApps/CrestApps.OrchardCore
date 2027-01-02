namespace CrestApps.OrchardCore.Surveys.Models;

/// <summary>
/// One question of a response that came from another system, with its answer as readable text. It is kept when the answer
/// can't be written as an answer to a question of the survey.
/// </summary>
public sealed class SurveyTranscriptEntry
{
    /// <summary>
    /// Gets or sets the question as the respondent saw it, as plain text.
    /// </summary>
    public string Question { get; set; }

    /// <summary>
    /// Gets or sets the answer, or <see langword="null"/> when there was none.
    /// </summary>
    public string Answer { get; set; }

    /// <summary>
    /// Gets or sets the right answer, or <see langword="null"/> when the other system kept none.
    /// </summary>
    public string RightAnswer { get; set; }

    /// <summary>
    /// Gets or sets the points given, or <see langword="null"/> when the answer wasn't graded.
    /// </summary>
    public decimal? Points { get; set; }

    /// <summary>
    /// Gets or sets the most points possible, or <see langword="null"/> when the question gives none.
    /// </summary>
    public decimal? MaxPoints { get; set; }

    /// <summary>
    /// Gets or sets the grader's comment, as plain text.
    /// </summary>
    public string Comment { get; set; }
}
