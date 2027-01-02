namespace CrestApps.OrchardCore.Learning.Surveys.ViewModels;

/// <summary>
/// The card on a survey's settings page that maps its score categories to courses.
/// </summary>
public class SurveyCourseSuggestionsViewModel
{
    /// <summary>
    /// Gets or sets a row for each score category.
    /// </summary>
    public IList<SurveyCourseSuggestionRowViewModel> Categories { get; set; } = [];
}
