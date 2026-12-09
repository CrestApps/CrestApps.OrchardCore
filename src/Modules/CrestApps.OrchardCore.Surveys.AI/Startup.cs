using CrestApps.Core.AI;
using CrestApps.OrchardCore.Surveys.AI.Drivers;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Core.Schemas;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.ResourceManagement;

namespace CrestApps.OrchardCore.Surveys.AI;

/// <summary>
/// Registers the Surveys AI services, admin actions and scripts.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddScoped<ISurveysAICompleter, SurveysAICompleter>();
        services.TryAddScoped<SurveyDefinitionSchemaBuilder>();
        services.TryAddScoped<SurveyScoringAssistant>();
        services.TryAddScoped<SurveyDraftAssistant>();
        services.TryAddScoped<SurveyAnswerSummarizer>();
        services.TryAddScoped<SurveyTranslationAssistant>();
        services.TryAddScoped<SurveyResultsReader>();
        services.AddDisplayDriver<Survey, SurveyAIActionsDisplayDriver>();
        services.AddTransient<IConfigureOptions<ResourceManagementOptions>, SurveysAIResourceManagementOptionsConfiguration>();
        services.AddShapeTableProvider<SurveyGradingToolsShapeTableProvider>();
    }
}

/// <summary>
/// Registers the Surveys AI tools while the Orchard Core AI Agent feature is on.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIToolsStartup(IStringLocalizer<AIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // The three tools were renamed to camelCase in 3.0.0. Their earlier names stay as aliases that carry their access,
        // so profiles, settings and role permissions that name them keep working.
        services.AddCoreAITool<ListSurveysTool>(SurveysAIConstants.Tools.ListSurveys)
            .WithTitle(S["List Surveys"])
            .WithDescription(S["Lists the surveys, polls and quizzes the user manages or may read the results of."])
            .WithCategory(S["Surveys"])
            .WithAlias(SurveysAIConstants.LegacyTools.ListSurveys, grantsAccess: true)
            .Selectable();

        services.AddCoreAITool<GetSurveyResultsTool>(SurveysAIConstants.Tools.GetSurveyResults)
            .WithTitle(S["Get Survey Results"])
            .WithDescription(S["Gets the results of a survey the user may read, as the Survey Results report shows them: counts and statistics per question, by version, collector or context, counts by status, a comparison across one question's choices and a trend over time."])
            .WithCategory(S["Surveys"])
            .WithAlias(SurveysAIConstants.LegacyTools.GetSurveyResults, grantsAccess: true)
            .Selectable();

        services.AddCoreAITool<CreateSurveyDraftTool>(SurveysAIConstants.Tools.CreateSurveyDraft)
            .WithTitle(S["Create Survey Draft"])
            .WithDescription(S["Creates a new survey, poll or quiz as a draft from a template of the new survey page, or drafted by the AI model from instructions or a document, for the user to review and publish."])
            .WithCategory(S["Surveys"])
            .WithAlias(SurveysAIConstants.LegacyTools.CreateSurveyDraft, grantsAccess: true)
            .Selectable();

        services.AddCoreAITool<GetSurveyTool>(SurveysAIConstants.Tools.GetSurvey)
            .WithTitle(S["Get Survey"])
            .WithDescription(S["Reads one survey the user manages: kind, status, versions, access settings, collectors, response count and its logic in plain words."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<EditSurveyDraftTool>(SurveysAIConstants.Tools.EditSurveyDraft)
            .WithTitle(S["Edit Survey Draft"])
            .WithDescription(S["Changes a survey's draft as the designer does: pages, questions, logic, scoring and the survey-wide settings, or shows their fields."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<PreviewSurveyPublishTool>(SurveysAIConstants.Tools.PreviewSurveyPublish)
            .WithTitle(S["Preview Survey Publish"])
            .WithDescription(S["Shows the problems and changes of publishing a survey's draft and returns the token publishing needs."])
            .WithCategory(S["Surveys"])
            .Selectable();

        // Publishing makes the draft live for every respondent and can change how answers already given are read.
        services.AddCoreAITool<PublishSurveyTool>(SurveysAIConstants.Tools.PublishSurvey)
            .WithTitle(S["Publish Survey"])
            .WithDescription(S["Publishes a survey's draft as a new version, with the token of its preview."])
            .WithCategory(S["Surveys"])
            .Selectable()
            .AsDestructive();

        // Closing stops every respondent at once and archiving takes the survey off the list.
        services.AddCoreAITool<SetSurveyStatusTool>(SurveysAIConstants.Tools.SetSurveyStatus)
            .WithTitle(S["Set Survey Status"])
            .WithDescription(S["Opens, closes, archives or unarchives a survey."])
            .WithCategory(S["Surveys"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<DeleteSurveyTool>(SurveysAIConstants.Tools.DeleteSurvey)
            .WithTitle(S["Delete Survey"])
            .WithDescription(S["Deletes a survey that has no responses."])
            .WithCategory(S["Surveys"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<DuplicateSurveyTool>(SurveysAIConstants.Tools.DuplicateSurvey)
            .WithTitle(S["Duplicate Survey"])
            .WithDescription(S["Copies a survey as a new draft under a new name."])
            .WithCategory(S["Surveys"])
            .Selectable();

        // Who may respond, anonymity and limits are the survey's access control and its promise to respondents.
        services.AddCoreAITool<SaveSurveyAccessTool>(SurveysAIConstants.Tools.SaveSurveyAccess)
            .WithTitle(S["Save Survey Access"])
            .WithDescription(S["Sets who may respond to a survey and how: audience, anonymity, dates, limits, CAPTCHA, statement and retention."])
            .WithCategory(S["Surveys"])
            .Selectable()
            .AsSecurity();

        services.AddCoreAITool<DiscardSurveyDraftTool>(SurveysAIConstants.Tools.DiscardSurveyDraft)
            .WithTitle(S["Discard Survey Draft"])
            .WithDescription(S["Throws away the unpublished changes of a survey's draft."])
            .WithCategory(S["Surveys"])
            .Selectable()
            .AsDestructive();

        services.AddCoreAITool<ResetSurveyAnonymitySecretTool>(SurveysAIConstants.Tools.ResetSurveyAnonymitySecret)
            .WithTitle(S["Reset Survey Anonymity Secret"])
            .WithDescription(S["Resets the unreadable anonymity secret of an anonymous survey. The secret is never shown."])
            .WithCategory(S["Surveys"])
            .Selectable()
            .AsSecurity();
    }
}
