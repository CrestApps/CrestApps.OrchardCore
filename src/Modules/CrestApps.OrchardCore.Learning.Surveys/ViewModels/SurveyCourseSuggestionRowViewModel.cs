using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Learning.Surveys.ViewModels;

/// <summary>
/// The courses one score category suggests.
/// </summary>
public class SurveyCourseSuggestionRowViewModel
{
    /// <summary>
    /// Gets or sets the code of the score category.
    /// </summary>
    public string Category { get; set; }

    /// <summary>
    /// Gets or sets the fewest points that suggest the courses.
    /// </summary>
    public decimal MinimumPoints { get; set; } = 1;

    /// <summary>
    /// Gets or sets the courses.
    /// </summary>
    public string[] CourseIds { get; set; } = [];

    /// <summary>
    /// Gets or sets the category's title.
    /// </summary>
    [BindNever]
    public string Title { get; set; }

    /// <summary>
    /// Gets or sets the chosen courses, as the course picker's initial items.
    /// </summary>
    [BindNever]
    public string CoursesJson { get; set; } = "[]";
}
