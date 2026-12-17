using CrestApps.Core;
using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Chat.ViewModels;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.DisplayManagement.Views;
using OrchardCore.Localization;
using OrchardCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.AI.Chat.Drivers;

internal sealed class AIProfileAnalyticsDisplayDriver : DisplayDriver<AIProfile>
{
    private static readonly LocalizationSource _dataProcessingAndMetricsSource = LocalizationSource.Create<AIProfileAnalyticsDisplayDriver>("Data processing and metrics");
    private static readonly LocalizationSource _analyticsSource = LocalizationSource.Create<AIProfileAnalyticsDisplayDriver>("Analytics");

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIProfileAnalyticsDisplayDriver"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIProfileAnalyticsDisplayDriver(
        IStringLocalizer<AIProfileAnalyticsDisplayDriver> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override IDisplayResult Edit(AIProfile profile, BuildEditorContext context)
    {
        return Initialize<EditAIProfileAnalyticsViewModel>("AIProfileAnalytics_Edit", model =>
        {
            var metadata = profile.GetOrCreate<AnalyticsMetadata>();
            model.EnableSessionMetrics = metadata.EnableSessionMetrics;
            model.EnableAIResolutionDetection = metadata.EnableAIResolutionDetection;
            model.EnableConversionMetrics = metadata.EnableConversionMetrics;
            model.ConversionGoals = metadata.ConversionGoals
            .Select(g => new ConversionGoalViewModel
            {
                Name = g.Name,
                Description = g.Description,
                MinScore = g.MinScore,
                MaxScore = g.MaxScore,
            })
        .ToList();
        }).Location(l => l.Zone("Content", "15").Tab(_dataProcessingAndMetricsSource, "10").Card(_analyticsSource, "15"))
        .RenderWhen(() => Task.FromResult(profile.Type == AIProfileType.Chat));
    }

    public override async Task<IDisplayResult> UpdateAsync(AIProfile profile, UpdateEditorContext context)
    {
        if (profile.Type != AIProfileType.Chat)
        {
            return Edit(profile, context);
        }

        var model = new EditAIProfileAnalyticsViewModel();
        await context.Updater.TryUpdateModelAsync(model, Prefix);

        var goals = model.ConversionGoals?.Where(g => !string.IsNullOrWhiteSpace(g.Name)).ToList() ?? [];

        if (model.EnableConversionMetrics)
        {
            if (goals.Count == 0)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ConversionGoals), S["At least one conversion goal is required when conversion metrics are enabled."]);
            }

            var duplicateNames = goals
                .GroupBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1)
                .Select(g => g.Key)
                .ToList();

            foreach (var duplicate in duplicateNames)
            {
                context.Updater.ModelState.AddModelError(Prefix, nameof(model.ConversionGoals), S["Duplicate goal name: '{0}'. Names must be unique.", duplicate]);
            }

            foreach (var goal in goals)
            {
                if (!IsValidKey(goal.Name))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.ConversionGoals), S["Goal name '{0}' is invalid. Only alphanumeric characters and underscores are allowed.", goal.Name]);
                }

                if (string.IsNullOrWhiteSpace(goal.Description))
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.ConversionGoals), S["Goal '{0}' requires a description.", goal.Name]);
                }

                if (goal.MinScore < 0)
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.ConversionGoals), S["Minimum score for goal '{0}' cannot be negative.", goal.Name]);
                }

                if (goal.MaxScore <= goal.MinScore)
                {
                    context.Updater.ModelState.AddModelError(Prefix, nameof(model.ConversionGoals), S["Maximum score for goal '{0}' must be greater than minimum score.", goal.Name]);
                }
            }
        }

        var metadata = profile.GetOrCreate<AnalyticsMetadata>();
        metadata.EnableSessionMetrics = model.EnableSessionMetrics;
        metadata.EnableAIResolutionDetection = model.EnableAIResolutionDetection;
        metadata.EnableConversionMetrics = model.EnableConversionMetrics;
        metadata.ConversionGoals = goals.Select(g => new ConversionGoal
        {
            Name = g.Name,
            Description = g.Description,
            MinScore = g.MinScore,
            MaxScore = g.MaxScore,
        }).ToList();

        profile.Put(metadata);

        return Edit(profile, context);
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
