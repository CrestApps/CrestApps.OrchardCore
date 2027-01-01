namespace CrestApps.OrchardCore.Surveys.Models;

/// <summary>
/// The page a respondent sees once they finished a survey. A module adds to it with a
/// <c>DisplayDriver&lt;SurveyEndingContext&gt;</c> that places shapes in its <c>Content</c> zone, such as the courses a needs
/// assessment suggests. It is not displayed for a kiosk, whose next visitor must not see it.
/// </summary>
public sealed class SurveyEndingContext
{
    /// <summary>
    /// Gets or sets the survey.
    /// </summary>
    public Survey Survey { get; set; }

    /// <summary>
    /// Gets or sets the response.
    /// </summary>
    public SurveyResponse Response { get; set; }
}
