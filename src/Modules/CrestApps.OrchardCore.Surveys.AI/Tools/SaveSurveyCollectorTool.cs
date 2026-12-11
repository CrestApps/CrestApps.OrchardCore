using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Services;
using CrestApps.OrchardCore.Surveys.Models;
using CrestApps.OrchardCore.Surveys.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Creates a web link or kiosk collector, or changes a collector, as the collector edit page does. Only the values given
/// change. It can remove a password but never sets or shows one: a person sets a password on the page.
/// </summary>
public sealed class SaveSurveyCollectorTool : SurveyDistributionToolBase
{
    private const string Refused = "Nothing was saved";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "collectorId": { "type": "string", "description": "The id of the collector to change (from listSurveyCollectors). Leave it out to create a collector." },
            "survey": { "type": "string", "description": "To create a collector: the survey's technical name or id." },
            "kind": { "type": "string", "enum": ["webLink", "kiosk"], "description": "To create a collector: a public web link (the default), or a kiosk that starts again after each response." },
            "name": { "type": "string", "description": "The name staff see." },
            "opens": { "type": ["string", "null"], "description": "When it starts accepting responses, as a local date and time in the user's time zone such as 2026-12-10T09:00. Empty or none clears it." },
            "closes": { "type": ["string", "null"], "description": "When it stops accepting responses, as a local date and time in the user's time zone. Empty or none clears it." },
            "maxResponses": { "type": ["integer", "null"], "description": "The most completed responses it accepts; 0 or null for no limit." },
            "culture": { "type": ["string", "null"], "description": "The culture it shows the survey in, such as fr-CA; empty for the visitor's own." },
            "variables": { "type": ["object", "null"], "additionalProperties": { "type": "string" }, "description": "The hidden variables it sets, as names and values; they replace the current ones. Null clears them." },
            "kioskResetSeconds": { "type": "integer", "description": "For a kiosk: how many seconds it shows the ending before it starts again, 3 to 300." },
            "removePassword": { "type": "boolean", "description": "True removes the password respondents must enter. A password can only be set on the collector's page." }
          },
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.SaveSurveyCollector;

    /// <inheritdoc />
    public override string Description => "Creates a web link or kiosk collector for a survey the user manages, or changes a collector: its name, when it opens and closes in the user's time zone, the most responses it takes, its culture, hidden variables and kiosk reset time. Only the values given change. It can remove a password but never sets or shows one.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var editor = services.GetRequiredService<SurveyCollectorEditor>();
        var collectorId = Read(arguments, "collectorId");
        var kind = Read(arguments, "kind");
        Survey survey;
        SurveyCollector collector;
        SurveyCollectorChanges values;
        var isNew = collectorId is null;

        if (isNew)
        {
            if (kind is not null && !string.Equals(kind, "webLink", StringComparison.OrdinalIgnoreCase) && !string.Equals(kind, "kiosk", StringComparison.OrdinalIgnoreCase))
            {
                return $"{Refused}: this tool creates web links and kiosks only. Create an invitation list with {SurveysAIConstants.Tools.SaveSurveyInvitationSettings}.";
            }

            string error;
            (survey, error) = await AuthorizeSurveyAsync(services, user, Read(arguments, "survey"), SurveyOperation.Manage, Refused, cancellationToken);

            if (survey is null)
            {
                return error;
            }

            collector = services.GetRequiredService<SurveyCollectorManager>().New(survey.ItemId, SurveyCollectorEditor.KindToCreate(kind));
            values = new SurveyCollectorChanges { Name = editor.DefaultName(kind) };
        }
        else
        {
            string error;
            (survey, collector, error) = await FindCollectorAsync(services, user, collectorId, Refused, cancellationToken);

            if (collector is null)
            {
                return error;
            }

            if (kind is not null && !string.Equals(kind, KindName(collector.Kind), StringComparison.OrdinalIgnoreCase))
            {
                return $"{Refused}: a collector's kind can't change; '{collector.Name}' stays a {KindName(collector.Kind)}. Create another collector instead.";
            }

            values = await editor.ReadAsync(collector);
        }

        if (Read(arguments, "name") is { } name)
        {
            values.Name = name;
        }

        if (Has(arguments, "opens"))
        {
            var (opens, error) = await ReadLocalTimeAsync(services, arguments, "opens");

            if (error is not null)
            {
                return $"{Refused}: {error}";
            }

            values.Opens = opens;
        }

        if (Has(arguments, "closes"))
        {
            var (closes, error) = await ReadLocalTimeAsync(services, arguments, "closes");

            if (error is not null)
            {
                return $"{Refused}: {error}";
            }

            values.Closes = closes;
        }

        if (Has(arguments, "maxResponses"))
        {
            values.MaxResponses = ReadInt(arguments, "maxResponses") is > 0 and var max ? max : null;
        }

        if (Has(arguments, "culture"))
        {
            values.Culture = Clears(arguments, "culture") ? null : Read(arguments, "culture");
        }

        if (Has(arguments, "variables"))
        {
            values.Variables = Clears(arguments, "variables") ? null : ReadVariables(arguments, "variables");
        }

        if (ReadInt(arguments, "kioskResetSeconds") is { } seconds)
        {
            values.KioskResetSeconds = seconds;
        }

        values.RemovePassword = ReadBool(arguments, "removePassword") == true;
        values.Password = null;

        var errors = await editor.SaveAsync(collector, values, isNew, cancellationToken);

        if (errors.Count > 0)
        {
            return Refusal(Refused, errors);
        }

        return Json(new
        {
            message = isNew ? "The collector was created." : "The collector was saved.",
            collector = await DescribeCollectorAsync(services, survey, collector, await MinimumGroupSizeAsync(services, survey)),
        });
    }
}
