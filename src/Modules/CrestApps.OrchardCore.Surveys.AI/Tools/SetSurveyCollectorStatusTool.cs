using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Opens or closes one collector without changing the survey's own status, as the collectors list's Open and Close
/// actions do. The page asks for a confirmation first, so this tool asks for approval.
/// </summary>
public sealed class SetSurveyCollectorStatusTool : SurveyDistributionToolBase
{
    private const string Refused = "Nothing was changed";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "collectorId": { "type": "string", "description": "The collector's id (from listSurveyCollectors)." },
            "status": { "type": "string", "enum": ["open", "closed"], "description": "open accepts responses through the collector again; closed stops them." }
          },
          "required": ["collectorId", "status"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.SetSurveyCollectorStatus;

    /// <inheritdoc />
    public override string Description => "Opens or closes one collector of a survey the user manages (a web link, a kiosk or an invitation list) without closing the survey. Closing stops the responses that come through that collector.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        CollectorStatus? status = Read(arguments, "status")?.ToLowerInvariant() switch
        {
            "open" => CollectorStatus.Open,
            "closed" or "close" => CollectorStatus.Closed,
            _ => null,
        };

        if (status is null)
        {
            return $"{Refused}: say whether the collector is open or closed.";
        }

        var (survey, collector, error) = await FindCollectorAsync(services, user, Read(arguments, "collectorId"), Refused, cancellationToken);

        if (collector is null)
        {
            return error;
        }

        if (collector.Status == status)
        {
            return Json(new
            {
                message = status == CollectorStatus.Open ? "The collector was already open." : "The collector was already closed.",
                collector = await DescribeCollectorAsync(services, survey, collector, await MinimumGroupSizeAsync(services, survey)),
            });
        }

        await services.GetRequiredService<SurveyCollectorEditor>().SetStatusAsync(collector, status.Value, cancellationToken);

        return Json(new
        {
            message = status == CollectorStatus.Open
                ? "The collector is open: it accepts responses again, within its own dates and limits and while the survey is open."
                : "The collector is closed: it stops taking responses. The survey and its other collectors stay as they were.",
            collector = await DescribeCollectorAsync(services, survey, collector, await MinimumGroupSizeAsync(services, survey)),
        });
    }
}
