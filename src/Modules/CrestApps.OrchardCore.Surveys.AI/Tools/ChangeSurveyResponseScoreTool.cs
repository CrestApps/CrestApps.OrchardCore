using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Access;
using CrestApps.OrchardCore.Surveys.Core.Scoring;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Sets the total score of a graded response with a reason, as the Change score form of the Grade page does: only for
/// someone who may grade the survey and change given scores, never on the user's own response nor on one of an anonymous
/// survey too few responses are like. The change is kept in the response's score history.
/// </summary>
public sealed class ChangeSurveyResponseScoreTool : SurveyResponsesToolBase
{
    private const string Refused = "Nothing was changed";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "responseId": { "type": "string", "description": "The response's id." },
            "score": { "type": "number", "description": "The new total score, from 0 to the response's most points." },
            "reason": { "type": "string", "description": "Why the score changes. It is kept in the score history." }
          },
          "required": ["responseId", "score", "reason"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.ChangeSurveyResponseScore;

    /// <inheritdoc />
    public override string Description => "Changes the total score of a graded survey or quiz response, with a reason kept in its score history. Pass or fail follows the new score. Needs the right to change given scores.";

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

        if (ReadDecimal(arguments, "score") is not { } score)
        {
            return $"{Refused}: give the new score as a number.";
        }

        var reason = Read(arguments, "reason");

        if (reason is null)
        {
            return $"{Refused}: say why the score changes.";
        }

        var result = await services.GetRequiredService<ISurveyGradingService>().ChangeScoreAsync(response.ItemId, score, SurveyUserIds.Of(user), reason, cancellationToken);

        if (!result.Succeeded)
        {
            return GradingError(Refused, result.Error);
        }

        var changed = result.Response ?? response;

        return Json(new
        {
            changed = true,
            responseId = changed.ItemId,
            score = changed.Score,
            maxScore = changed.MaxScore,
            percent = changed.Percent,
            passed = changed.Passed,
            note = "The score keeps this total until the response is scored again.",
        });
    }
}
