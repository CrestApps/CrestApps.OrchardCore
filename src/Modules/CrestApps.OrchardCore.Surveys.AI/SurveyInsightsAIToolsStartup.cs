using CrestApps.Core.AI;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Surveys.AI;

/// <summary>
/// Registers the Surveys AI tools that summarize written answers, translate a survey and work with its versions, while
/// the Orchard Core AI Agent feature is on. The surveys agent names them.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class SurveyInsightsAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyInsightsAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SurveyInsightsAIToolsStartup(IStringLocalizer<SurveyInsightsAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<SummarizeSurveyAnswersTool>(SurveysAIConstants.Tools.SummarizeSurveyAnswers)
            .WithTitle(S["Summarize Survey Answers"])
            .WithDescription(S["Summarizes the answers to a written question of a survey into themes and sentiment, from untrusted respondent text."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<GetSurveyTranslationsTool>(SurveysAIConstants.Tools.GetSurveyTranslations)
            .WithTitle(S["Get Survey Translations"])
            .WithDescription(S["Lists the texts of a survey's draft in one culture, with which translations are missing or out of date."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<SaveSurveyTranslationsTool>(SurveysAIConstants.Tools.SaveSurveyTranslations)
            .WithTitle(S["Save Survey Translations"])
            .WithDescription(S["Saves translated texts of a survey into its draft for one culture."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<ListSurveyVersionsTool>(SurveysAIConstants.Tools.ListSurveyVersions)
            .WithTitle(S["List Survey Versions"])
            .WithDescription(S["Lists a survey's published versions with their notes, dates and response counts."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<CompareSurveyVersionsTool>(SurveysAIConstants.Tools.CompareSurveyVersions)
            .WithTitle(S["Compare Survey Versions"])
            .WithDescription(S["Says what changed between two versions of a survey, or between a version and the draft."])
            .WithCategory(S["Surveys"])
            .Selectable();

        // Restoring replaces the draft's unpublished changes, which can't be undone.
        services.AddCoreAITool<RestoreSurveyVersionTool>(SurveysAIConstants.Tools.RestoreSurveyVersion)
            .WithTitle(S["Restore Survey Version"])
            .WithDescription(S["Copies an old version of a survey over its draft, replacing the draft's unpublished changes."])
            .WithCategory(S["Surveys"])
            .AsDestructive()
            .Selectable();
    }
}
