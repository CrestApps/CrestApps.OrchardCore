namespace CrestApps.OrchardCore.Learning.Surveys.Models;

/// <summary>
/// The courses a survey suggests from its score categories, kept in the survey's properties.
/// </summary>
public sealed class SurveyCourseSuggestions
{
    /// <summary>
    /// Gets or sets what each score category suggests.
    /// </summary>
    public IList<SurveyCourseSuggestion> Categories { get; set; } = [];
}
