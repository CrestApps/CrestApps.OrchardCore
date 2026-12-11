using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Records;
using CrestApps.OrchardCore.Surveys.AI.Drivers;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.AI.Tools;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Surveys.AI;

/// <summary>
/// Registers the AI tools of survey responses, grading, question banks and templates, and the self-service tool of a
/// person's own responses, while the Orchard Core AI Agent feature is on. Each tool goes through the services its admin
/// page uses, with the same permission and the same anonymity rules.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class SurveyResponsesAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyResponsesAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SurveyResponsesAIToolsStartup(IStringLocalizer<SurveyResponsesAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        // Responses and grading.
        services.AddCoreAITool<ListSurveyResponsesTool>(SurveysAIConstants.Tools.ListSurveyResponses)
            .WithTitle(S["List Survey Responses"])
            .WithDescription(S["Lists a survey's responses with their status, dates, score and pass or fail. Respondents stay hidden on anonymous surveys and below the minimum group size."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<GetSurveyResponseTool>(SurveysAIConstants.Tools.GetSurveyResponse)
            .WithTitle(S["Get Survey Response"])
            .WithDescription(S["Reads one survey response: answers, score, grading state and score history, under the same anonymity rules as the responses page."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<ListSurveyGradingQueueTool>(SurveysAIConstants.Tools.ListSurveyGradingQueue)
            .WithTitle(S["List Survey Grading Queue"])
            .WithDescription(S["Lists the survey and quiz responses waiting for a person to grade them, on the surveys the user may grade or on one survey."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<GradeSurveyResponseTool>(SurveysAIConstants.Tools.GradeSurveyResponse)
            .WithTitle(S["Grade Survey Response"])
            .WithDescription(S["Gives points, comments and feedback to the questions of a response that need a person. Points the assistant proposed are recorded as AI-assisted."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<ChangeSurveyResponseScoreTool>(SurveysAIConstants.Tools.ChangeSurveyResponseScore)
            .WithTitle(S["Change Survey Response Score"])
            .WithDescription(S["Changes the total score of a graded response, with a reason kept in its score history."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<RegradeSurveyResponseTool>(SurveysAIConstants.Tools.RegradeSurveyResponse)
            .WithTitle(S["Regrade Survey Response"])
            .WithDescription(S["Scores one completed response again against its answer key."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<VoidSurveyResponseTool>(SurveysAIConstants.Tools.VoidSurveyResponse)
            .WithTitle(S["Void Survey Responses"])
            .WithDescription(S["Voids chosen responses of a survey with a reason, so they stop counting in results, limits and grades."])
            .WithCategory(S["Surveys"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<DeleteSurveyResponseTool>(SurveysAIConstants.Tools.DeleteSurveyResponse)
            .WithTitle(S["Delete Survey Responses"])
            .WithDescription(S["Deletes chosen responses of a survey for good."])
            .WithCategory(S["Surveys"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<RegradeSurveyVersionsTool>(SurveysAIConstants.Tools.RegradeSurveyVersions)
            .WithTitle(S["Regrade Survey Versions"])
            .WithDescription(S["Scores every completed response of chosen versions of a survey again with one version's answer key. Pass or fail can change for many people."])
            .WithCategory(S["Surveys"])
            .AsDestructive()
            .Selectable();

        services.AddCoreAITool<RetrySurveyResponseUpkeepTool>(SurveysAIConstants.Tools.RetrySurveyResponseUpkeep)
            .WithTitle(S["Retry Survey Response Upkeep"])
            .WithDescription(S["Makes background upkeep try again the responses of a survey it stopped trying after too many failures."])
            .WithCategory(S["Surveys"])
            .Selectable();

        // Question banks.
        services.AddCoreAITool<ListBankQuestionsTool>(SurveysAIConstants.Tools.ListBankQuestions)
            .WithTitle(S["List Bank Questions"])
            .WithDescription(S["Lists a question bank's questions with their type, tags, difficulty and whether each is retired."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<SaveBankQuestionTool>(SurveysAIConstants.Tools.SaveBankQuestion)
            .WithTitle(S["Save Bank Question"])
            .WithDescription(S["Adds a question to a question bank, or changes one, through the bank's question editor."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<ChangeBankQuestionsTool>(SurveysAIConstants.Tools.ChangeBankQuestions)
            .WithTitle(S["Change Bank Questions"])
            .WithDescription(S["Retires, restores, or moves chosen questions of a question bank to another bank."])
            .WithCategory(S["Surveys"])
            .Selectable();

        services.AddCoreAITool<DeleteBankQuestionsTool>(SurveysAIConstants.Tools.DeleteBankQuestions)
            .WithTitle(S["Delete Bank Questions"])
            .WithDescription(S["Deletes chosen questions of a question bank for good."])
            .WithCategory(S["Surveys"])
            .AsDestructive()
            .Selectable();

        // Templates.
        services.AddCoreAITool<CreateSurveyTemplateFromSurveyTool>(SurveysAIConstants.Tools.CreateSurveyTemplateFromSurvey)
            .WithTitle(S["Create Survey Template From Survey"])
            .WithDescription(S["Saves a survey's draft as a reusable template new surveys can start from."])
            .WithCategory(S["Surveys"])
            .Selectable();

        // Question banks and survey templates are records of the generic record tools (listRecords, getRecord, saveRecord,
        // deleteRecord), with the permission of their pages. Their admin forms post their own view models, so the record
        // tools replay an editor of the same fields that only they use, with the rules of the pages' services.
        services.AddDisplayDriver<QuestionBank, QuestionBankRecordEditorDriver>();
        services.AddAIRecordKind<QuestionBank>(SurveysAIConstants.RecordKinds.QuestionBank, kind => kind
            .WithTitle(S["Question bank"])
            .WithDescription(S["a question bank: a named set of questions that surveys and quizzes draw from, with its technical name, title, description and tags. Deleting a bank deletes its questions; published surveys keep the questions they drew. List a bank's questions with listBankQuestions and change them with saveBankQuestion and changeBankQuestions"])
            .WithPermission(SurveysPermissions.ManageQuestionBanks)
            .WithReadPermission(SurveysPermissions.ViewQuestionBanks)
            .WithProjection(SurveyRecordKinds.DescribeBank)
            .FindUsing(SurveyRecordKinds.FindBankAsync)
            .ListUsing(SurveyRecordKinds.ListBanksAsync)
            .NewUsing(SurveyRecordKinds.NewBankAsync)
            .ValidateUsing(SurveyRecordKinds.ValidateBankAsync)
            .SaveUsing(SurveyRecordKinds.SaveBankAsync)
            .DeleteUsing(SurveyRecordKinds.DeleteBankAsync)
            .UseEditorReplay());

        services.AddDisplayDriver<SurveyTemplate, SurveyTemplateRecordEditorDriver>();
        services.AddAIRecordKind<SurveyTemplate>(SurveysAIConstants.RecordKinds.SurveyTemplate, kind => kind
            .WithTitle(S["Survey template"])
            .WithDescription(S["a survey template new surveys can start from: its title, technical name, description, kind (Survey, Quiz or Poll), icon and position, with the number of its pages and questions. Its questions are copied from a survey with createSurveyTemplateFromSurvey and kept as they are when the template changes"])
            .WithPermission(SurveysPermissions.ManageSurveyTemplates)
            .WithProjection(SurveyRecordKinds.DescribeTemplate)
            .FindUsing(SurveyRecordKinds.FindTemplateAsync)
            .ListUsing(SurveyRecordKinds.ListTemplatesAsync)
            .NewUsing(SurveyRecordKinds.NewTemplateAsync)
            .ValidateUsing(SurveyRecordKinds.ValidateTemplateAsync)
            .SaveUsing(SurveyRecordKinds.SaveTemplateAsync)
            .DeleteUsing(SurveyRecordKinds.DeleteTemplateAsync)
            .UseEditorReplay());

        // Self-service: the signed-in person's own responses.
        services.AddCoreAITool<ListMySurveyResponsesTool>(SurveysAIConstants.Tools.ListMySurveyResponses)
            .WithTitle(S["List My Survey Responses"])
            .WithDescription(S["Lists the surveys the signed-in person answered or started, with a link to continue or review each."])
            .WithCategory(S["Surveys"])
            .Selectable();
    }
}

/// <summary>
/// Registers the AI tool that imports a QTI file from the media library into a question bank, while the Orchard Core AI
/// Agent and Surveys QTI features are on: the QTI import format exists only with the QTI feature.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent, SurveysConstants.Features.Qti)]
public sealed class SurveyQtiAIToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SurveyQtiAIToolsStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SurveyQtiAIToolsStartup(IStringLocalizer<SurveyQtiAIToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAITool<ImportQuestionBankFileTool>(SurveysAIConstants.Tools.ImportQuestionBankFile)
            .WithTitle(S["Import Question Bank File"])
            .WithDescription(S["Imports the questions of a QTI 2.1 or 3.0 file from the media library into a question bank, or only checks it."])
            .WithCategory(S["Surveys"])
            .Selectable();
    }
}
