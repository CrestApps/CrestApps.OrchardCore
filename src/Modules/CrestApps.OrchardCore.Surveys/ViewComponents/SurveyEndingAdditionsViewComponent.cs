using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.AspNetCore.Mvc;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.ModelBinding;

namespace CrestApps.OrchardCore.Surveys.ViewComponents;

/// <summary>
/// Shows what modules add to the page a respondent sees once they finished a survey: the shapes their display drivers of
/// <see cref="SurveyEndingContext"/> place.
/// </summary>
public sealed class SurveyEndingAdditionsViewComponent : ViewComponent
{
    private readonly IDisplayManager<SurveyEndingContext> _displayManager;
    private readonly IUpdateModelAccessor _updateModelAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyEndingAdditionsViewComponent"/> class.
    /// </summary>
    /// <param name="displayManager">The display manager.</param>
    /// <param name="updateModelAccessor">The update model accessor.</param>
    public SurveyEndingAdditionsViewComponent(IDisplayManager<SurveyEndingContext> displayManager, IUpdateModelAccessor updateModelAccessor)
    {
        _displayManager = displayManager;
        _updateModelAccessor = updateModelAccessor;
    }

    /// <summary>
    /// Shows the additions of a response's ending.
    /// </summary>
    /// <param name="survey">The survey.</param>
    /// <param name="response">The response.</param>
    /// <returns>The additions.</returns>
    public async Task<IViewComponentResult> InvokeAsync(Survey survey, SurveyResponse response)
        => View(await _displayManager.BuildDisplayAsync(new SurveyEndingContext { Survey = survey, Response = response }, _updateModelAccessor.ModelUpdater));
}
