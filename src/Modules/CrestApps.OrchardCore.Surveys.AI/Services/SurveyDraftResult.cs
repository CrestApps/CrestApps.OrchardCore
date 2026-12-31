using CrestApps.OrchardCore.Surveys.Controls;
using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.AI.Services;

/// <summary>
/// The result of drafting a survey with AI.
/// </summary>
public sealed class SurveyDraftResult
{
    /// <summary>
    /// Gets or sets why no draft was made, or <see langword="null"/>.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets or sets the survey that was drafted. Respondents see nothing of the draft until its author publishes it.
    /// </summary>
    public Survey Survey { get; set; }

    /// <summary>
    /// Gets or sets the number of pages the model wrote.
    /// </summary>
    public int Pages { get; set; }

    /// <summary>
    /// Gets or sets the number of questions the model wrote.
    /// </summary>
    public int Questions { get; set; }

    /// <summary>
    /// Gets or sets whether the instructions were longer than the model is given, so their end was left out.
    /// </summary>
    public bool InstructionsCut { get; set; }

    /// <summary>
    /// Gets or sets what the model wrote that was not added to the survey, because the survey has its own.
    /// </summary>
    public IReadOnlyList<string> NotAdded { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the survey was not scored and the new pages made it so.
    /// </summary>
    public bool MadeScored { get; set; }

    /// <summary>
    /// Gets or sets the names of the new questions that were set to 0 points, because the survey is scored and the model
    /// gave them neither points nor a right answer.
    /// </summary>
    public IReadOnlyList<string> WithoutPoints { get; set; } = [];

    /// <summary>
    /// Gets or sets the problems the publish checks found in the draft.
    /// </summary>
    public IReadOnlyList<SurveyValidationMessage> Messages { get; set; } = [];
}
