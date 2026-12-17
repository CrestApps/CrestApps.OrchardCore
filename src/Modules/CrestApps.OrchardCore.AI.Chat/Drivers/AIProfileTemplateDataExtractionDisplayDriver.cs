using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Chat.Drivers;

/// <summary>
/// Display driver for the AI profile template data extraction shape.
/// </summary>
public sealed class AIProfileTemplateDataExtractionDisplayDriver : DisplayDriver<AIProfileTemplate>
{
    private static readonly LocalizationSource _dataProcessingAndMetricsSource = LocalizationSource.Create<AIProfileTemplateDataExtractionDisplayDriver>("Data processing and metrics");
    private static readonly LocalizationSource _dataExtractionSource = LocalizationSource.Create<AIProfileTemplateDataExtractionDisplayDriver>("Data extraction");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileTemplateDataExtractionDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileTemplateDataExtractionDisplayDriver(
        IStringLocalizer<AIProfileTemplateDataExtractionDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIProfileTemplate template, BuildEditorContext context)
    {
        return Initialize<AIProfileDataExtractionViewModel>("AIProfileDataExtraction_Edit", model =>
        {
            var settings = template.GetOrCreate<AIProfileDataExtractionSettings>();

            model.EnableDataExtraction = settings.EnableDataExtraction;
            model.ExtractionCheckInterval = settings.ExtractionCheckInterval;
            model.Entries = settings.DataExtractionEntries
            .Select(e => new DataExtractionEntryViewModel
            {
                Name = e.Name,
                Description = e.Description,
                AllowMultipleValues = e.AllowMultipleValues,
                IsUpdatable = e.IsUpdatable,
            })
        .ToList();
        }).Location(l => l.Zone("Content", "5").Tab(_dataProcessingAndMetricsSource, "10").Card(_dataExtractionSource, "5"))
        .RenderWhen(() => Task.FromResult(template.Source == AITemplateSources.Profile));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfileTemplate template, UpdateEditorContext context)
    {
        if (template.Source != AITemplateSources.Profile)
        {
            return null;
        }

        var model = new AIProfileDataExtractionViewModel();

        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var entries = model.Entries?.Where(e => !string.IsNullOrWhiteSpace(e.Name)).ToList() ?? [];

        if (model.EnableDataExtraction)
        {
            if (entries.Count == 0)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Entries), S["At least one extraction entry is required when data extraction is enabled."]);
            }

            var duplicateNames = entries
                .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            foreach (var duplicate in duplicateNames)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.Entries), S["Duplicate entry name: '{0}'. Names must be unique.", duplicate]);
            }

            foreach (var entry in entries)
            {
                if (!IsValidKey(entry.Name))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.Entries), S["Entry name '{0}' is invalid. Only alphanumeric characters and underscores are allowed.", entry.Name]);
                }
            }
        }

        if (model.ExtractionCheckInterval < 1)
        {
            model.ExtractionCheckInterval = 1;
        }

        var dataExtractionSettings = template.GetOrCreate<AIProfileDataExtractionSettings>();
        dataExtractionSettings.EnableDataExtraction = model.EnableDataExtraction;
        dataExtractionSettings.ExtractionCheckInterval = model.ExtractionCheckInterval;
        dataExtractionSettings.DataExtractionEntries = entries.Select(e => new DataExtractionEntry
        {
            Name = e.Name,
            Description = e.Description,
            AllowMultipleValues = e.AllowMultipleValues,
            IsUpdatable = e.IsUpdatable,
        }).ToList();
        template.Put(dataExtractionSettings);

        return Edit(template, context);
    }

    private static bool IsValidKey(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        foreach (var c in name)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
            {
                return false;
            }
        }

        return true;
    }
}
