using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Lists the responses waiting for a person to grade them, as the grading queue does, through
/// <see cref="ISurveyGradingQueue"/>: on every survey the user may grade, or on one survey. The queue never lists the
/// user's own responses nor the responses of an anonymous survey too few people completed, and names nobody on an
/// anonymous survey.
/// </summary>
public sealed class ListSurveyGradingQueueTool : SurveyResponsesToolBase
{
    private const int MaxResults = 50;

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "Optional. Only this survey, by its technical name or id. Leave it out for every survey the user may grade." },
            "skip": { "type": "integer", "description": "Optional. How many responses to skip, to read the next page. Default 0." },
            "take": { "type": "integer", "description": "Optional. How many responses to return, at most 50. Default 25." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.ListSurveyGradingQueue;

    /// <inheritdoc />
    public override string Description => "Lists the survey and quiz responses waiting for a person to grade them, on the surveys the user may grade or on one survey: the response id gradeSurveyResponse takes, the survey, the respondent (never on an anonymous survey) and how many questions need grading.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var queue = services.GetRequiredService<ISurveyGradingQueue>();
        var reference = Read(arguments, "survey");
        Survey survey = null;

        if (reference is not null)
        {
            survey = await FindSurveyAsync(services, reference, cancellationToken);

            if (survey is null)
            {
                return $"Nothing was listed: there is no survey '{reference}'. Find it with {SurveysAIConstants.Tools.ListSurveys}.";
            }

            if (!await queue.CanGradeAsync(user, survey.ItemId, cancellationToken))
            {
                return $"Nothing was listed: the user isn't allowed to grade the responses of the survey '{survey.Name}'.";
            }
        }
        else if (!await queue.CanOpenAsync(user, cancellationToken))
        {
            return "Nothing was listed: the user isn't allowed to grade survey responses.";
        }

        var skip = Math.Max(0, ReadInt(arguments, "skip") ?? 0);
        var take = Math.Clamp(ReadInt(arguments, "take") ?? 25, 1, MaxResults);
        var (count, items) = await queue.ListAsync(user, survey?.ItemId, skip, take, cancellationToken);
        var surveyIds = items.Select(item => item.SurveyId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();
        var surveys = surveyIds.Length == 0
            ? new Dictionary<string, Survey>(StringComparer.Ordinal)
            : (await services.GetRequiredService<SurveyStore>().GetAsync(surveyIds, cancellationToken)).ToDictionary(item => item.ItemId, StringComparer.Ordinal);
        var names = services.GetRequiredService<SurveyRespondentNames>();
        var rows = new List<object>();

        foreach (var response in items)
        {
            surveys.TryGetValue(response.SurveyId ?? string.Empty, out var itemSurvey);

            var anonymous = await names.IsAnonymousAsync(response, cancellationToken) && !response.IsTest;

            rows.Add(new
            {
                responseId = response.ItemId,
                label = await names.GetLabelAsync(itemSurvey, response, cancellationToken),
                survey = itemSurvey?.Name,
                surveyTitle = itemSurvey?.Title,
                respondent = await names.GetAsync(response, itemSurvey, cancellationToken),
                completed = await ShownTimeAsync(services, response.CompletedUtc, anonymous),
                questionsToGrade = response.Answers?.Values.Count(answer => answer is not null && answer.ManualScore is null && answer.AutoScore is null && answer.MaxPoints is not null) ?? 0,
            });
        }

        return Json(new
        {
            survey = survey?.Name,
            count,
            skip,
            responses = rows,
            note = rows.Count == 0 ? "No response is waiting for grading." : null,
        });
    }
}
