using CrestApps.Core;
using CrestApps.OrchardCore.Learning.Core.Services;
using CrestApps.OrchardCore.Learning.Surveys.Core.Suggestions;
using CrestApps.OrchardCore.Learning.Surveys.Models;
using CrestApps.OrchardCore.Learning.Surveys.ViewModels;
using CrestApps.OrchardCore.Surveys;
using CrestApps.OrchardCore.Surveys.Models;
using OrchardCore.ContentManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.Learning.Surveys.Drivers;

/// <summary>
/// Maps the score categories of a survey to the courses they suggest, on the survey's settings page. A survey without
/// score categories shows no card.
/// </summary>
internal sealed class SurveyCourseSuggestionsDisplayDriver : DisplayDriver<Survey>
{
    private static readonly LocalizationSource _cardSource = LocalizationSource.Create<SurveyCourseSuggestionsDisplayDriver>("Suggested courses");

    private readonly IContentManager _contentManager;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyCourseSuggestionsDisplayDriver"/> class.
    /// </summary>
    /// <param name="contentManager">The content manager.</param>
    public SurveyCourseSuggestionsDisplayDriver(IContentManager contentManager)
    {
        _contentManager = contentManager;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(Survey survey, BuildEditorContext context)
        => survey?.Draft?.ScoreCategories is not { Count: > 0 } categories
            ? null
            : Initialize<SurveyCourseSuggestionsViewModel>("SurveyCourseSuggestions_Edit", async model =>
            {
                var suggestions = SurveyCourseSuggestionService.Of(survey).Categories;

                foreach (var category in categories)
                {
                    var suggestion = suggestions.FirstOrDefault(item => string.Equals(item.Category, category.Name, StringComparison.OrdinalIgnoreCase)) ?? new SurveyCourseSuggestion();

                    model.Categories.Add(new SurveyCourseSuggestionRowViewModel
                    {
                        Category = category.Name,
                        Title = string.IsNullOrWhiteSpace(category.Title) ? category.Name : category.Title,
                        MinimumPoints = suggestion.MinimumPoints,
                        CourseIds = [.. suggestion.CourseIds],
                        CoursesJson = await CoursePickerItems.GetChosenJsonAsync(_contentManager, suggestion.CourseIds),
                    });
                }
            }).Location(l => l.Zone("Content", "10").Card(_cardSource, "70")).OnGroup(SurveysConstants.AccessEditorGroupId);

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(Survey survey, UpdateEditorContext context)
    {
        if (survey.Draft?.ScoreCategories is not { Count: > 0 } categories)
        {
            return null;
        }

        var model = new SurveyCourseSuggestionsViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var names = categories.Select(category => category.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        survey.Put(new SurveyCourseSuggestions
        {
            Categories =
            [
                .. model.Categories
                    .Where(row => row.CourseIds is { Length: > 0 } && names.Contains(row.Category ?? string.Empty))
                    .Select(row => new SurveyCourseSuggestion
                    {
                        Category = row.Category,
                        MinimumPoints = Math.Max(0, row.MinimumPoints),
                        CourseIds = [.. row.CourseIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal)],
                    }),
            ],
        });

        return Edit(survey, context);
    }
}
