using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Scores one response again with its version's answer key, as the Score again button of the Grade page does: only for
/// someone who may grade the survey and change given scores, never on the user's own response nor on one of an anonymous
/// survey too few responses are like. A total set by hand is dropped, and the history says so.
/// </summary>
public sealed class RegradeSurveyResponseTool : SurveyResponsesToolBase
{
    private const string Refused = "Nothing was scored again";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "responseId": { "type": "string", "description": "The response's id." },
            "reason": { "type": "string", "description": "Optional. Why the response is scored again. It is kept in the score history." }
          },
          "required": ["responseId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.RegradeSurveyResponse;

    /// <inheritdoc />
    public override string Description => "Scores one completed survey or quiz response again against its answer key, for example after the key was fixed. A total someone set by hand is dropped. Needs the right to change given scores.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var responseId = Read(arguments, "responseId");
        var (response, survey) = await FindResponseAsync(services, responseId, cancellationToken);

        if (response is null)
        {
            return $"{Refused}: there is no response '{responseId}'.";
        }

        if (!await services.GetRequiredService<ISurveyGradingQueue>().CanGradeAsync(user, response.SurveyId, cancellationToken))
        {
            return $"{Refused}: the user isn't allowed to grade the responses of the survey '{survey.Name}'.";
        }

        var rules = services.GetRequiredService<SurveyGradingRules>();

        if (await GradeSurveyResponseTool.GradingRefusalAsync(rules, user, survey, response, Refused, cancellationToken) is { } refusal)
        {
            return refusal;
        }

        if (!await rules.CanChangeScoresAsync(user, survey, response, cancellationToken))
        {
            return $"{Refused}: the user isn't allowed to change given scores on the survey '{survey.Name}'.";
        }

        var before = response.Score;
        var result = await services.GetRequiredService<ISurveyGradingService>().RegradeAsync(response.ItemId, SurveyUserIds.Of(user), Read(arguments, "reason"), cancellationToken);

        if (!result.Succeeded)
        {
            return GradingError(Refused, result.Error);
        }

        var regraded = result.Response ?? response;

        return Json(new
        {
            scored = true,
            responseId = regraded.ItemId,
            scoreBefore = before,
            score = regraded.Score,
            maxScore = regraded.MaxScore,
            percent = regraded.Percent,
            passed = regraded.Passed,
            grading = regraded.Grading.ToString(),
        });
    }
}
