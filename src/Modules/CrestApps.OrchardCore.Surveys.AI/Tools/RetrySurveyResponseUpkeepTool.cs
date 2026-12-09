using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Has background upkeep try again the responses of a survey it stopped trying after too many failures in a row, as the
/// Retry upkeep button of the responses page does (<see cref="SurveyResponseList.RetryUpkeepAsync"/>), with the same
/// permission.
/// </summary>
public sealed class RetrySurveyResponseUpkeepTool : SurveyResponsesToolBase
{
    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "survey": { "type": "string", "description": "The survey's technical name or id." }
          },
          "required": ["survey"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.RetrySurveyResponseUpkeep;

    /// <inheritdoc />
    public override string Description => "Makes background upkeep try again, on its next run, the responses of a survey it stopped trying after too many failures in a row. Returns how many responses will be tried again.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.RetryUpkeep, "Nothing was retried", cancellationToken);

        if (survey is null)
        {
            return error;
        }

        var list = services.GetRequiredService<SurveyResponseList>();
        var stopped = await list.CountUpkeepStoppedAsync(survey.ItemId, cancellationToken);

        if (stopped == 0)
        {
            return $"Nothing was retried: background upkeep is not stuck on any response of the survey '{survey.Name}'.";
        }

        var cleared = await list.RetryUpkeepAsync(survey.ItemId, cancellationToken);

        return Json(new
        {
            survey = survey.Name,
            triedAgain = cleared,
            stillStopped = Math.Max(0, stopped - cleared),
            note = $"Background upkeep will try {cleared} responses again on its next run.",
        });
    }
}
