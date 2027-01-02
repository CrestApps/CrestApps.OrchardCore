using CrestApps.OrchardCore.Surveys.Models;

namespace CrestApps.OrchardCore.Surveys.Services;

/// <summary>
/// A past response to write with <see cref="ISurveyResponseImporter"/>.
/// </summary>
public sealed class SurveyResponseImport
{
    /// <summary>
    /// Gets or sets the survey the response belongs to.
    /// </summary>
    public Survey Survey { get; set; }

    /// <summary>
    /// Gets or sets the response. One with the id of a stored response replaces it.
    /// </summary>
    public SurveyResponse Response { get; set; }

    /// <summary>
    /// Gets or sets the name of the collector it came through. It is matched before <see cref="SurveyResponse.CollectorId"/>,
    /// because ids differ between sites.
    /// </summary>
    public string CollectorName { get; set; }

    /// <summary>
    /// Gets or sets whether a new response counts toward the limits of its respondent, such as the attempts of a quiz. An
    /// anonymous response never does, because nobody is named.
    /// </summary>
    public bool CountsTowardLimits { get; set; }
}
