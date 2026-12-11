using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Surveys.Core.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Surveys.AI.Tools;

/// <summary>
/// Says where to download a collector's QR code for print: the admin address of the SVG image the collectors list's QR
/// Code button opens, not the image itself.
/// </summary>
public sealed class GetSurveyCollectorQrCodeTool : SurveyDistributionToolBase
{
    private const string Refused = "No QR code was made";

    private static readonly JsonElement _schema = Schema("""
        {
          "type": "object",
          "properties": {
            "collectorId": { "type": "string", "description": "The id of a web link or kiosk collector (from listSurveyCollectors)." }
          },
          "required": ["collectorId"],
          "additionalProperties": false
        }
        """);

    /// <inheritdoc />
    public override string Name => SurveysAIConstants.Tools.GetSurveyCollectorQrCode;

    /// <inheritdoc />
    public override string Description => "Gives the admin address of the QR code of a web link or kiosk collector of a survey the user manages, an SVG image to download and print, with the public link it opens.";

    /// <inheritdoc />
    public override JsonElement JsonSchema => _schema;

    /// <inheritdoc />
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var (_, collector, error) = await FindCollectorAsync(services, user, Read(arguments, "collectorId"), Refused, cancellationToken);

        if (collector is null)
        {
            return error;
        }

        // An invitation list has no public link: each person invited gets a personal link, so a printed code would only
        // open a page that asks for one.
        if (!HasPublicLink(collector.Kind))
        {
            return $"{Refused}: '{collector.Name}' is a {KindName(collector.Kind)}, which has no public link to print. QR codes are for web links and kiosks.";
        }

        return Json(new
        {
            id = collector.ItemId,
            name = collector.Name,
            kind = KindName(collector.Kind),
            qrCode = AdminPath(services, $"surveys/collectors/{collector.ItemId}/qr.svg"),
            link = services.GetService<SurveyLinkService>()?.BuildLink(collector.Token),
            note = "Open the QR code address while signed in to the admin to download the SVG image for print. Scanning it opens the link.",
        });
    }
}
