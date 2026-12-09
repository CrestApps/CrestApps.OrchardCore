using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Surveys.AI.Services;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Grades a response as its Grade page does. Without grades it reads the page: the questions that give points, their
/// answers, the grader guidance and which ones need a person. With grades it saves them as the page saves them: only for
/// someone who may grade the survey (<see cref="ISurveyGradingQueue.CanGradeAsync"/>), never the user's own response nor
/// one of an anonymous survey too few responses are like (<see cref="SurveyGradingRules.RefuseAsync"/>), and a score that
/// was already given changes only for someone who may change scores. The questions whose points the assistant proposed
/// are recorded as AI-assisted, as the AI scoring help records them.
/// </summary>
public sealed class GradeSurveyResponseTool : SurveyResponsesToolBase
{
    private const string Refused = "Nothing was graded";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "responseId": { "type": "string", "description": "The response's id, from listSurveyGradingQueue." },
            "grades": {
              "type": "array",
              "description": "Optional. The points to give. Leave it out to read the questions, their answers, the grader guidance and the most points of each first.",
              "items": {
                "type": "object",
                "properties": {
                  "questionId": { "type": "string", "description": "The question's id, from the questions this tool returns." },
                  "points": { "type": "number", "description": "The points, from 0 to the question's most points." },
                  "comment": { "type": "string", "description": "Optional. A comment on this answer for the respondent." },
                  "suggestedByAssistant": { "type": "boolean", "description": "True when you, the assistant, proposed these points; false when the person told you the points to give. Default true. Points you proposed are recorded as AI-assisted." }
                },
                "required": ["questionId", "points"],
                "additionalProperties": false
              }
            },
            "feedback": { "type": "string", "description": "Optional. Overall feedback for the respondent. Leave it out to keep the feedback as it is." }
          },
          "required": ["responseId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.GradeSurveyResponse;

    /// <inheritdoc />
    public override string Description => "Grades a survey or quiz response. Without grades it returns the questions that give points, with the answer, the grader guidance, the most points and whether a person must grade it. With grades it saves the points, comments and feedback; points the assistant proposed are recorded as AI-assisted.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var responseId = Read(arguments, "responseId");
        var (response, survey) = await FindResponseAsync(services, responseId, cancellationToken);

        if (response is null)
        {
            return $"{Refused}: there is no response '{responseId}'. Find it with {SurveysAIConstants.Tools.ListSurveyGradingQueue}.";
        }

        if (!await services.GetRequiredService<ISurveyGradingQueue>().CanGradeAsync(user, response.SurveyId, cancellationToken))
        {
            return $"{Refused}: the user isn't allowed to grade the responses of the survey '{survey.Name}'.";
        }

        var rules = services.GetRequiredService<SurveyGradingRules>();

        if (await GradingRefusalAsync(rules, user, survey, response, Refused, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (!TryReadGrades(arguments, out var grades, out var problem))
        {
            return $"{Refused}: {problem}";
        }

        var feedback = arguments.ContainsKey("feedback") ? Read(arguments, "feedback") ?? string.Empty : null;

        if (grades.Count == 0 && feedback is null)
        {
            return await DescribeAsync(services, user, rules, survey, response, cancellationToken);
        }

        var scores = grades.ToDictionary(grade => grade.QuestionId, grade => grade.Points, StringComparer.Ordinal);

        // Without the right to change scores, a grader gives points only to the questions that need grading.
        if (SurveyScoreChangeChecks.GradingChangesGivenScores(response, scores) && !await rules.CanChangeScoresAsync(user, survey, response, cancellationToken))
        {
            return $"{Refused}: these points change a score that was already given, and only someone allowed to change scores may do that. Give points only to the questions that need grading.";
        }

        var comments = grades
            .Where(grade => grade.Comment is not null)
            .ToDictionary(grade => grade.QuestionId, grade => grade.Comment, StringComparer.Ordinal);
        var grading = services.GetRequiredService<ISurveyGradingService>();
        var result = await grading.GradeAsync(response.ItemId, scores, comments, feedback, SurveyUserIds.Of(user), cancellationToken);

        if (!result.Succeeded)
        {
            return GradingError(Refused, result.Error);
        }

        var assisted = new List<string>();

        foreach (var grade in grades.Where(grade => grade.SuggestedByAssistant))
        {
            if ((await grading.RecordScoringHelpAsync(response.ItemId, grade.QuestionId, cancellationToken)).Succeeded)
            {
                assisted.Add(grade.QuestionId);
            }
        }

        var graded = result.Response ?? response;

        return Json(new
        {
            graded = true,
            responseId = graded.ItemId,
            grading = graded.Grading.ToString(),
            score = graded.Score,
            maxScore = graded.MaxScore,
            percent = graded.Percent,
            passed = graded.Passed,
            aiAssisted = assisted.Count == 0 ? null : assisted,
            note = graded.Grading == GradingStatus.Pending ? "Some questions still need grading." : null,
        });
    }

    /// <summary>
    /// Says why a user may not open a response for grading, or <see langword="null"/> when they may.
    /// </summary>
    /// <param name="rules">The grading rules.</param>
    /// <param name="user">The user.</param>
    /// <param name="survey">The survey.</param>
    /// <param name="response">The response.</param>
    /// <param name="refused">How the sentence starts.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The sentence, or <see langword="null"/>.</returns>
    internal static async Task<string> GradingRefusalAsync(SurveyGradingRules rules, ClaimsPrincipal user, Survey survey, SurveyResponse response, string refused, CancellationToken cancellationToken)
        => await rules.RefuseAsync(user, survey, response, cancellationToken) switch
        {
            SurveyGradingRefusal.OwnResponse => $"{refused}: this is the user's own response. Someone else must grade it.",
            SurveyGradingRefusal.HiddenGroup => $"{refused}: this survey is anonymous, and too few of its responses are like this one. It is hidden so no one can be recognized (the minimum is {await rules.MinimumGroupSizeAsync(survey)}).",
            _ => null,
        };

    // The Grade page: the questions that give points (those the respondent was shown), with their answers and guidance.
    private static async Task<string> DescribeAsync(IServiceProvider services, ClaimsPrincipal user, SurveyGradingRules rules, Survey survey, SurveyResponse response, CancellationToken cancellationToken)
    {
        var versionCache = services.GetRequiredService<ISurveyVersionCache>();
        var version = await versionCache.GetAsync(response.SurveyVersionId, cancellationToken);

        // A response Regrade versions scored with another version's key shows that key's guidance.
        var definition = await SurveyScoringKeys.ScoringDefinitionAsync(versionCache, response, version, version?.Definition ?? survey.Draft, cancellationToken);
        var registry = services.GetRequiredService<ISurveyControlRegistry>();
        var names = services.GetRequiredService<SurveyRespondentNames>();
        var questions = new List<object>();

        foreach (var question in definition?.Pages?.SelectMany(page => page.Questions ?? []) ?? [])
        {
            if (question is null || registry.GetScorer(question.ControlType) is null)
            {
                continue;
            }

            response.Answers.TryGetValue(question.Id ?? string.Empty, out var answer);

            if (answer?.MaxPoints is null)
            {
                // A question the respondent was not shown, or one that gives no points.
                continue;
            }

            questions.Add(new
            {
                questionId = question.Id,
                question = string.IsNullOrWhiteSpace(question.Title) ? question.Name : question.Title,
                answer = AnswerText(services, question, answer, definition),
                points = answer.Score,
                maxPoints = answer.MaxPoints.Value,
                needsGrading = answer.Score is null,
                comment = string.IsNullOrWhiteSpace(answer.GraderComment) ? null : answer.GraderComment,
                graderGuidance = string.IsNullOrWhiteSpace(question.Scoring?.GraderGuidance) ? null : question.Scoring.GraderGuidance,
                aiAssisted = answer.AIAssisted ? true : (bool?)null,
            });
        }

        return Json(new
        {
            graded = false,
            responseId = response.ItemId,
            label = await names.GetLabelAsync(survey, response, cancellationToken),
            survey = survey.Name,
            respondent = await names.GetAsync(response, survey, cancellationToken),
            status = StatusText(response.Status),
            grading = response.Grading.ToString(),
            score = response.Score,
            maxScore = response.MaxScore,
            feedback = string.IsNullOrWhiteSpace(response.Feedback) ? null : response.Feedback,
            canChangeGivenScores = await rules.CanChangeScoresAsync(user, survey, response, cancellationToken),
            questions,
            note = "Nothing was graded yet. Call gradeSurveyResponse again with grades to save points. Give points only to the questions that need grading, unless canChangeGivenScores is true.",
            notice = SurveyRespondentText.Notice,
        });
    }

    private static bool TryReadGrades(AIFunctionArguments arguments, out List<Grade> grades, out string problem)
    {
        grades = [];
        problem = null;

        var node = ReadNode(arguments, "grades");

        if (node is null)
        {
            return true;
        }

        if (node is not JsonArray array)
        {
            problem = "grades must be a list of { questionId, points }.";

            return false;
        }

        foreach (var item in array)
        {
            if (item is not JsonObject grade
                || grade["questionId"]?.ToString() is not { Length: > 0 } questionId
                || !TryReadNumber(grade["points"], out var points))
            {
                problem = "each grade needs a questionId and points as a number.";

                return false;
            }

            if (grades.Any(existing => string.Equals(existing.QuestionId, questionId.Trim(), StringComparison.Ordinal)))
            {
                problem = $"the question '{questionId}' is graded twice.";

                return false;
            }

            grades.Add(new Grade(
                questionId.Trim(),
                points,
                grade["comment"]?.ToString(),
                grade["suggestedByAssistant"] is not JsonValue suggested || !suggested.TryGetValue<bool>(out var flag) || flag));
        }

        return true;
    }

    private static bool TryReadNumber(JsonNode node, out decimal number)
    {
        number = 0;

        if (node is not JsonValue value)
        {
            return false;
        }

        if (value.TryGetValue(out decimal direct))
        {
            number = direct;

            return true;
        }

        if (value.TryGetValue(out double floating))
        {
            number = (decimal)floating;

            return true;
        }

        return value.TryGetValue(out string text) && decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out number);
    }

    private sealed record Grade(string QuestionId, decimal Points, string Comment, bool SuggestedByAssistant);
}
