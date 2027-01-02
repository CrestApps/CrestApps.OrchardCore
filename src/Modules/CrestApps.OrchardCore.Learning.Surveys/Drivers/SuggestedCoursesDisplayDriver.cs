using CrestApps.OrchardCore.Learning.Surveys.Core.Suggestions;
using CrestApps.OrchardCore.Learning.Surveys.ViewModels;
using CrestApps.OrchardCore.Surveys.Models;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Learning.Surveys.Drivers;

/// <summary>
/// Shows the courses a survey suggests on the page after it, from the respondent's own answers.
/// </summary>
internal sealed class SuggestedCoursesDisplayDriver : DisplayDriver<SurveyEndingContext>
{
    private readonly SurveyCourseSuggestionService _suggestions;

    /// <summary>
    /// Initializes a new instance of the <see cref="SuggestedCoursesDisplayDriver"/> class.
    /// </summary>
    /// <param name="suggestions">The service that picks the courses.</param>
    public SuggestedCoursesDisplayDriver(SurveyCourseSuggestionService suggestions)
    {
        _suggestions = suggestions;
    }

    /// <inheritdoc />
    public override async Task<IDisplayResult> DisplayAsync(SurveyEndingContext ending, BuildDisplayContext context)
    {
        var courses = await _suggestions.SuggestAsync(ending.Survey, ending.Response);

        return courses.Count == 0
            ? null
            : Initialize<SuggestedCoursesViewModel>("SurveySuggestedCourses", model => model.Courses = courses).Location("Content:10");
    }
}
