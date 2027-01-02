using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.ViewModels;

/// <summary>
/// The questions and answers of a response that came from another system, as readable text.
/// </summary>
public class SurveyTranscriptViewModel
{
    /// <summary>
    /// Gets or sets the response.
    /// </summary>
    public SurveyResponse Response { get; set; }

    /// <summary>
    /// Gets or sets what the review shows.
    /// </summary>
    public ReviewShows Shows { get; set; }
}
