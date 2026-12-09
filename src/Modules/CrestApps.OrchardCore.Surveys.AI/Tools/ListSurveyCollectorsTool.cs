using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Lists the collectors of a survey, as its Collect Responses page does: web links, kiosks, invitation lists and embeds.
/// </summary>
public sealed class ListSurveyCollectorsTool : SurveyDistributionToolBase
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
    public override string Name => SurveysAIConstants.Tools.ListSurveyCollectors;

    /// <inheritdoc />
    public override string Description => "Lists the collectors of a survey the user manages: web links, kiosks, invitation lists and embeds, each with its id, kind, whether it is open or closed, when it opens and closes in the user's time zone, its limits, its completed responses (none on an anonymous survey below its minimum group size), and the public link of a web link or kiosk. It never shows a password or the personal links of an invitation list.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.Manage, "Nothing was listed", cancellationToken);

        if (survey is null)
        {
            return error;
        }

        var minimumGroupSize = await MinimumGroupSizeAsync(services, survey);
        var collectors = new List<object>();

        foreach (var collector in await services.GetRequiredService<SurveyCollectorStore>().ListBySurveyAsync(survey.ItemId, cancellationToken))
        {
            collectors.Add(await DescribeCollectorAsync(services, survey, collector, minimumGroupSize));
        }

        return Json(new
        {
            survey = new { name = survey.Name, title = survey.Title, status = survey.Status.ToString() },
            collectors,
            note = collectors.Count == 0
                ? $"The survey has no collector yet: it gets a default web link when it is first published, or create one with {SurveysAIConstants.Tools.SaveSurveyCollector}."
                : null,
        });
    }
}
