using CrestApps.OrchardCore.AI.Agents;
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
            agent.DisplayText = S["Surveys Agent"];
            agent.Description = S["Works with surveys, polls and quizzes: lists the ones the user manages or may read the results of, reads a survey's results with counts, statistics and a few written answers per question, and drafts a new survey, poll or quiz from instructions or a document for the user to review. Hand it any job about surveys, polls, quizzes, questionnaires or their results. Pass the survey's name, what it is for and what it should ask, and whether it is a survey, a poll or a quiz."];
            agent.Instructions = """
                You work with surveys, polls and quizzes.
                - Find a survey with list_surveys before you read its results with get_survey_results.
                - create_survey_draft only saves a draft. Tell the person to review it in the survey designer and publish it there; you can't publish it.
                - Report results as the counts and statistics the tool gives; don't guess at answers it didn't return.
                """;

            agent.AddTools(
                SurveysAIConstants.Tools.ListSurveys,
                SurveysAIConstants.Tools.GetSurveyResults,
                SurveysAIConstants.Tools.CreateSurveyDraft);
        });
    }
}
