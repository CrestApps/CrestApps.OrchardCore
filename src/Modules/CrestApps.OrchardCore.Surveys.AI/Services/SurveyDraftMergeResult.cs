namespace CrestApps.OrchardCore.Surveys.AI.Services;

/// <summary>
/// What became of the pages a model wrote for a survey that has pages already.
/// </summary>
public sealed class SurveyDraftMergeResult
{
    /// <summary>
    /// Gets or sets the names of new questions and variables the draft already uses. When there are any, nothing was added.
    /// </summary>
    public IReadOnlyList<string> ReusedNames { get; set; } = [];

    /// <summary>
    /// Gets or sets what the model wrote that was not added, because the survey has its own.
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
}
