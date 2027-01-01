namespace CrestApps.OrchardCore.Learning.Surveys.ViewModels;

/// <summary>
/// What the list of evaluation rules reads about a rule's survey.
/// </summary>
public class EvaluationRuleRowViewModel
{
    /// <summary>
    /// Gets or sets the survey's title, or <see langword="null"/> when it no longer exists.
    /// </summary>
    public string SurveyTitle { get; set; }
}
