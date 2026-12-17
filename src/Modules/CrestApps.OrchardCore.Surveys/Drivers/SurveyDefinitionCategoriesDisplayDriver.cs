using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.Localization;
using OrchardCore;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.Surveys.Drivers;

/// <summary>
/// Edits the score categories and bands of a survey definition.
/// </summary>
internal sealed class SurveyDefinitionCategoriesDisplayDriver : DisplayDriver<SurveyDefinition>
{
    private static readonly LocalizationSource _scoringSource = LocalizationSource.Create<SurveyDefinitionCategoriesDisplayDriver>("Scoring");
    private static readonly LocalizationSource _scoreCategoriesSource = LocalizationSource.Create<SurveyDefinitionCategoriesDisplayDriver>("Score categories");
    private static readonly LocalizationSource _scoreBandsSource = LocalizationSource.Create<SurveyDefinitionCategoriesDisplayDriver>("Score bands");

    internal readonly IStringLocalizer S;

    public SurveyDefinitionCategoriesDisplayDriver(IStringLocalizer<SurveyDefinitionCategoriesDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(SurveyDefinition definition, BuildEditorContext context)
        => Combine(
            Initialize<SurveyCategoriesEditViewModel>("SurveyDefinitionCategories_Edit", model => Populate(definition, model))
                .Location(l => l.Zone("Content", "4").Tab(_scoringSource, "2").Card(_scoreCategoriesSource, "40")),
            Initialize<SurveyCategoriesEditViewModel>("SurveyDefinitionBands_Edit", model => Populate(definition, model))
                .Location(l => l.Zone("Content", "5").Tab(_scoringSource, "2").Card(_scoreBandsSource, "50")));

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(SurveyDefinition definition, UpdateEditorContext context)
    {
        var model = new SurveyCategoriesEditViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        definition.ScoreCategories = model.Categories
            .Where(category => category is not null && !string.IsNullOrWhiteSpace(category.Title))
            .Select((category, index) => new ScoreCategory
            {
                Id = string.IsNullOrWhiteSpace(category.Id) ? IdGenerator.GenerateId() : category.Id,
                Name = SurveyNames.IsValidVariableCode(category.Name?.Trim()) ? category.Name.Trim() : $"category_{index + 1}",
                Title = category.Title.Trim(),
            })
            .ToList();
        definition.ScoreBands = model.Bands
            .Where(band => band is not null && !string.IsNullOrWhiteSpace(band.Label))
            .Select(band => new ScoreBand
            {
                Id = string.IsNullOrWhiteSpace(band.Id) ? IdGenerator.GenerateId() : band.Id,
                MinPercent = Math.Clamp(band.MinPercent, 0, 100),
                Label = band.Label.Trim(),
                Message = band.Message?.Trim(),
                Passing = band.Passing,
            })
            .OrderByDescending(band => band.MinPercent)
            .ToList();

        return Edit(definition, context);
    }

    private static void Populate(SurveyDefinition definition, SurveyCategoriesEditViewModel model)
    {
        model.Categories = definition.ScoreCategories.ToList();
        model.Bands = definition.ScoreBands.OrderByDescending(band => band.MinPercent).ToList();
    }
}
