using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using CrestApps.OrchardCore.Surveys.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Infrastructure.Html;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;
using OrchardCore;

namespace CrestApps.OrchardCore.Surveys.Drivers;

/// <summary>
/// Edits the endings of a survey definition.
/// </summary>
internal sealed class SurveyDefinitionEndingsDisplayDriver : DisplayDriver<SurveyDefinition>
{
    private static readonly LocalizationSource _endingsSource = LocalizationSource.Create<SurveyDefinitionEndingsDisplayDriver>("Endings");

    private readonly ISurveyControlRegistry _registry;
    private readonly IHtmlSanitizerService _htmlSanitizer;

    internal readonly IStringLocalizer S;

    public SurveyDefinitionEndingsDisplayDriver(
        ISurveyControlRegistry registry,
        IHtmlSanitizerService htmlSanitizer,
        IStringLocalizer<SurveyDefinitionEndingsDisplayDriver> stringLocalizer)
    {
        _registry = registry;
        _htmlSanitizer = htmlSanitizer;
        S = stringLocalizer;
    }

    /// <inheritdoc />
    public override IDisplayResult Edit(SurveyDefinition definition, BuildEditorContext context)
        => Initialize<SurveyEndingsEditViewModel>("SurveyDefinitionEndings_Edit", model =>
        {
            model.Endings = definition.Endings.ToList();
            model.EndingRules = definition.Endings.Select(ending => SurveyRuleJson.Write(ending.Condition?.Rule)).ToList();
            model.DefaultEndingId = definition.Endings.FirstOrDefault(ending => ending.IsDefault)?.Id;
            model.Sources = SurveyRuleSources.Build(definition, _registry, int.MaxValue);
        }).Location(l => l.Zone("Content", "1").Tab(_endingsSource, "3").Card(_endingsSource, "10"));

    /// <inheritdoc />
    public override async Task<IDisplayResult> UpdateAsync(SurveyDefinition definition, UpdateEditorContext context)
    {
        var model = new SurveyEndingsEditViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var endings = new List<SurveyEnding>();
        var ids = new HashSet<string>(StringComparer.Ordinal);

        // The editor shows the rule of an ending only, so a kept ending keeps its "hide when" mode and its formula (set
        // by a recipe or an import). This editor saves with every Save draft, even when nobody opened Endings.
        var earlier = definition.Endings
            .Where(ending => !string.IsNullOrEmpty(ending?.Id))
            .GroupBy(ending => ending.Id, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Condition, StringComparer.Ordinal);

        for (var i = 0; i < model.Endings.Count; i++)
        {
            var ending = model.Endings[i];

            if (ending is null || (string.IsNullOrWhiteSpace(ending.Title) && string.IsNullOrWhiteSpace(ending.Message) && string.IsNullOrWhiteSpace(ending.RedirectUrl)))
            {
                continue;
            }

            var existing = !string.IsNullOrWhiteSpace(ending.Id) && earlier.ContainsKey(ending.Id);
            var kept = existing ? earlier[ending.Id] : null;

            // A new ending comes with the id the list script gave it, so it can be picked as the default before it is
            // saved. An id that is missing or repeated is replaced, and so is a new one that isn't plain letters and digits.
            if (string.IsNullOrWhiteSpace(ending.Id)
                || (!existing && !ending.Id.All(char.IsAsciiLetterOrDigit))
                || !ids.Add(ending.Id))
            {
                ending.Id = IdGenerator.GenerateId();
                ids.Add(ending.Id);
            }

            ending.Name = SurveyNames.IsValidVariableCode(ending.Name?.Trim()) ? ending.Name.Trim() : $"ending_{endings.Count + 1}";
            ending.Message = string.IsNullOrWhiteSpace(ending.Message) ? null : _htmlSanitizer.Sanitize(ending.Message);
            ending.RedirectUrl = string.IsNullOrWhiteSpace(ending.RedirectUrl) ? null : ending.RedirectUrl.Trim();

            var rule = i < model.EndingRules.Count ? SurveyRuleJson.Read(model.EndingRules[i]) : null;
            ending.Condition = SurveyVisibilityEdits.WithRule(kept, rule);
            endings.Add(ending);
        }

        if (endings.Count == 0)
        {
            context.Updater.ModelState.AddModelError(Prefix, nameof(model.Endings), S["The survey needs at least one ending."]);
        }

        var defaultId = endings.Any(ending => ending.Id == model.DefaultEndingId) ? model.DefaultEndingId : endings.FirstOrDefault()?.Id;

        foreach (var ending in endings)
        {
            ending.IsDefault = ending.Id == defaultId;
        }

        if (endings.Count > 0)
        {
            definition.Endings = endings;
        }

        return Edit(definition, context);
    }
}
