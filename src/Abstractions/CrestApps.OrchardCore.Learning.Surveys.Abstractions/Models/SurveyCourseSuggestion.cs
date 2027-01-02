namespace CrestApps.OrchardCore.Learning.Surveys.Models;

/// <summary>
/// The courses a score category of a survey suggests.
/// </summary>
public sealed class SurveyCourseSuggestion
{
    /// <summary>
    /// Gets or sets the code of the score category, which stays the same when the survey is copied or exported.
    /// </summary>
    public string Category { get; set; }

    /// <summary>
    /// Gets or sets the fewest points of the category that suggest the courses.
    /// </summary>
    public decimal MinimumPoints { get; set; } = 1;

    /// <summary>
    /// Gets or sets the courses.
    /// </summary>
    public IList<string> CourseIds { get; set; } = [];
}
