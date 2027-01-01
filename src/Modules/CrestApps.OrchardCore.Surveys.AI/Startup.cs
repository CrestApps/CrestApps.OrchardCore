using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Surveys.AI.Drivers;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.AI.Tools.Access;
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
        services.AddCoreAITool<ListSurveysTool>(SurveysAIConstants.Tools.ListSurveys)
            .WithTitle(S["List surveys"])
            .WithDescription(S["Lists the site's surveys, polls and quizzes."])
            .WithCategory(S["Surveys"])
            .AsRead()
            .RequirePermission(SurveysPermissions.ViewSurveyResponses)
            .Selectable();

        services.AddCoreAITool<GetSurveyResultsTool>(SurveysAIConstants.Tools.GetSurveyResults)
            .WithTitle(S["Get survey results"])
            .WithDescription(S["Gets the results of a survey the user may read: counts, statistics and a few written answers per question."])
            .WithCategory(S["Surveys"])
            .AsRead()
            .RequirePolicy<ViewSurveyResultsPolicy>()
            .Selectable();

        services.AddCoreAITool<CreateSurveyDraftTool>(SurveysAIConstants.Tools.CreateSurveyDraft)
            .WithTitle(S["Create survey draft"])
            .WithDescription(S["Drafts a new survey, poll or quiz from instructions or a document, for the user to review and publish."])
            .WithCategory(S["Surveys"])
            .AsWrite()
            .RequirePermission(SurveysPermissions.ManageOwnSurveys)
            .Selectable();

        services.AddCoreAITool<AddSurveyPagesTool>(SurveysAIConstants.Tools.AddSurveyPages)
            .WithTitle(S["Add survey pages"])
            .WithDescription(S["Drafts more pages of a survey from instructions or a document and adds them to its draft, for the user to review and publish."])
            .WithCategory(S["Surveys"])
            .AsWrite()
            .RequirePolicy<ManageSurveyPolicy>()
            .Selectable();
    }
}
