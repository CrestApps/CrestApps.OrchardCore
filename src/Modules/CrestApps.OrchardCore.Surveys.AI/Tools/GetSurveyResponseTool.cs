using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Runtime;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Reads one response as its Details page shows it: answers, score, grading state and score history. A response of an
/// anonymous survey opens only under the responses list's small-group rule (<see cref="SurveyResponseList.OpenAsync"/>),
/// names nobody, shows its days only and hides a version too few responses share.
/// </summary>
public sealed class GetSurveyResponseTool : SurveyResponsesToolBase
{
    private const string Refused = "Nothing was read";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "responseId": { "type": "string", "description": "The response's id, from listSurveyResponses or listSurveyGradingQueue." }
          },
          "required": ["responseId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.GetSurveyResponse;

    /// <inheritdoc />
    public override string Description => "Reads one survey response: its answers, score, pass or fail, grading state, grader comments and score history. A response of an anonymous survey names nobody, shows days instead of times, and is refused when too few responses are like it.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var responseId = Read(arguments, "responseId");
        var (response, survey) = await FindResponseAsync(services, responseId, cancellationToken);

        if (response is null)
        {
            return $"{Refused}: there is no response '{responseId}'. Find it with {SurveysAIConstants.Tools.ListSurveyResponses}.";
        }

        if (!await services.GetRequiredService<ISurveyAuthorizationService>().AuthorizeAsync(user, survey, SurveyOperation.ViewResponses, cancellationToken))
        {
            return $"{Refused}: the user isn't allowed to read the responses of the survey '{survey.Name}'.";
        }

        var list = services.GetRequiredService<SurveyResponseList>();
        var opening = await list.OpenAsync(survey, response, cancellationToken);

        if (!opening.Shows)
        {
            return $"{Refused}: this survey is anonymous, and too few of its responses are like this one. It is hidden so no one can be recognized (the minimum is {opening.MinimumGroupSize}).";
        }

        var version = await services.GetRequiredService<SurveyRuntimeVersions>().GetAsync(survey, response, cancellationToken);
        var definition = version?.Definition;

        if (definition is null)
        {
            return $"{Refused}: the version this response was given on can't be found.";
        }

        var anonymous = SurveyAnonymity.IsAnonymous(survey) && !response.IsTest;
        var names = services.GetRequiredService<SurveyRespondentNames>();
        var answers = new List<object>();

        foreach (var page in definition.Pages ?? [])
        {
            foreach (var question in page.Questions ?? [])
            {
                if (question is null || response.Answers is null || !response.Answers.TryGetValue(question.Id ?? string.Empty, out var answer) || answer is null)
                {
                    continue;
                }

                answers.Add(new
                {
                    questionId = question.Id,
                    question = string.IsNullOrWhiteSpace(question.Title) ? question.Name : question.Title,
                    answer = AnswerText(services, question, answer, definition),
                    points = answer.Score,
                    maxPoints = answer.MaxPoints,
                    needsGrading = answer.MaxPoints is not null && answer.Score is null ? true : (bool?)null,
                    graderComment = string.IsNullOrWhiteSpace(answer.GraderComment) ? null : answer.GraderComment,
                    aiAssisted = answer.AIAssisted ? true : (bool?)null,
                });
            }
        }

        var categories = definition.ScoreCategories?
            .Where(category => category is not null && !string.IsNullOrEmpty(category.Id))
            .ToDictionary(category => category.Id, category => category.Title ?? category.Name, StringComparer.Ordinal) ?? new Dictionary<string, string>(StringComparer.Ordinal);
        var history = new List<object>();

        foreach (var change in response.ScoreHistory ?? [])
        {
            history.Add(new
            {
                when = await ShownTimeAsync(services, change.ChangedUtc, anonymous),
                kind = change.Kind.ToString(),
                from = change.From,
                to = change.To,
                questionId = change.QuestionId,
                reason = change.Reason,
            });
        }

        var mayRemove = await services.GetRequiredService<ISurveyAuthorizationService>().AuthorizeAsync(user, survey, SurveyOperation.DeleteResponses, cancellationToken)
            && await list.MayRemoveAsync(user, survey, response, cancellationToken);

        return Json(new
        {
            id = response.ItemId,
            label = await names.GetLabelAsync(survey, response, cancellationToken),
            survey = survey.Name,
            surveyTitle = survey.Title,
            version = opening.Attributes.ShowsVersion ? response.VersionNumber : (int?)null,
            status = StatusText(response.Status),
            test = response.IsTest ? true : (bool?)null,
            respondent = await names.GetAsync(response, survey, cancellationToken),
            started = await ShownTimeAsync(services, response.StartedUtc, anonymous),
            completed = await ShownTimeAsync(services, response.CompletedUtc, anonymous),
            submittedAtDeadline = response.AutoSubmitted ? true : (bool?)null,
            statementAccepted = anonymous ? null : await LocalTimeAsync(services, response.StatementAcceptedUtc),
            grading = response.Grading.ToString(),
            score = response.Score,
            maxScore = response.MaxScore,
            percent = response.Percent,
            passed = response.Passed,
            feedback = string.IsNullOrWhiteSpace(response.Feedback) ? null : response.Feedback,
            categoryScores = response.CategoryScores?.Select(category => new
            {
                category = categories.TryGetValue(category.Key, out var name) ? name : category.Key,
                score = category.Value,
            }),
            answers,
            scoreHistory = history.Count == 0 ? null : history,
            mayVoidOrDelete = mayRemove,
            notice = SurveyRespondentText.Notice,
        });
    }
}
