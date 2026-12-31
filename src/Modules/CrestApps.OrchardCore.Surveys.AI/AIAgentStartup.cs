using CrestApps.Core.AI.Agents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Surveys.AI;

/// <summary>
/// Adds the Surveys Agent while Surveys AI is on.
/// </summary>
[RequireFeatures(AIFeatureIds.Agent)]
public sealed class AIAgentStartup : StartupBase
{
    /// <summary>
    /// The name of the agent.
    /// </summary>
    public const string AgentName = "surveys-agent";

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AIAgentStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AIAgentStartup(IStringLocalizer<AIAgentStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIAgent(AgentName, agent =>
        {
            agent.DisplayText = S["Surveys agent"];
            agent.Description = S["Works with surveys, polls and quizzes: lists them, reads a survey's results with counts, statistics and a few written answers per question, and drafts a new survey, poll or quiz from instructions or a document, a few pages at a time when it is large, for the user to review. Hand it any job about surveys, polls, quizzes, questionnaires or their results. Pass the survey's name, what it is for and what it should ask, and whether it is a survey, a poll or a quiz."];
            agent.Instructions = """
                You work with surveys, polls and quizzes.
                - Find a survey with list_surveys before you read its results with get_survey_results.
                - Draft a survey of up to about five pages with one create_survey_draft call. Draft a larger one in parts: the first pages with create_survey_draft, then the next ones with add_survey_pages, at most five pages a call and one call at a time, until every page of the instructions or document is there. Pass each part in full: every question with its choices, what is required, and when it shows.
                - After the last part, compare the draft's pages and questions with what was asked for, and say what is missing. Tell the person which problems the tools returned, in plain words, and what to change in the designer to fix them.
                - Always end with a link to the survey designer: the designer address the tools return, as a Markdown link.
                - The tools only save a draft. Tell the person to review it in the survey designer and publish it there; you can't publish it.
                - Report results as the counts and statistics the tool gives; don't guess at answers it didn't return.
                """;

            agent.AddTools(
                SurveysAIConstants.Tools.ListSurveys,
                SurveysAIConstants.Tools.GetSurveyResults,
                SurveysAIConstants.Tools.CreateSurveyDraft,
                SurveysAIConstants.Tools.AddSurveyPages);
        });
    }
}
