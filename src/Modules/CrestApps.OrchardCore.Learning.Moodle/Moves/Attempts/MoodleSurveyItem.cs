using CrestApps.OrchardCore.Surveys.Models;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Moodle.Moves.Attempts;

/// <summary>
/// A quiz or survey of a course with the survey it owns.
/// </summary>
/// <param name="Item">The course item.</param>
/// <param name="Survey">The survey.</param>
internal sealed record MoodleSurveyItem(ContentItem Item, Survey Survey)
{
    /// <summary>
    /// Gets or sets the published version, or <see langword="null"/> when there is none.
    /// </summary>
    public SurveyVersion Version { get; set; }
}
