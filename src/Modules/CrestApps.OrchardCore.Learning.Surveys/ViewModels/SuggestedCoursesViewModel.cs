using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Learning.Surveys.ViewModels;

/// <summary>
/// The courses suggested on the page after a survey.
/// </summary>
public class SuggestedCoursesViewModel
{
    /// <summary>
    /// Gets or sets the courses.
    /// </summary>
    public IReadOnlyList<ContentItem> Courses { get; set; } = [];
}
