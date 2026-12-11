using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Services;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Marketing.AI;

/// <summary>
/// Returns who a campaign would go to now, counted (<see cref="CampaignAudienceService"/>): its segment's customers and
/// those of them a campaign reaches (active, with an e-mail, accepting marketing), or its mailing list's subscribed
/// members, read through the Outreach audience its run reads. A mailing list is counted only for a caller who may send to
/// mailing lists. It returns counts only, never a recipient's name or address.
/// </summary>
internal sealed class GetCampaignAudienceTool : MarketingAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "getCampaignAudience";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "campaignId": {
          "type": "string",
          "description": "The campaign's id, from listRecords with kind marketingCampaign."
        }
      },
      "required": ["campaignId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Returns who a campaign would go to now: its segment's customers and how many can be emailed, or its mailing list's subscribed members. Counts only, never addresses. Opted-out addresses are skipped when it is sent, so fewer may receive it.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (ReadString(arguments, "campaignId") is not { } campaignId)
        {
            return "Nothing was read: give the campaign's id. Use listRecords with kind marketingCampaign to find it.";
        }

        if (await services.GetRequiredService<ICampaignStore>().FindByIdAsync(campaignId, cancellationToken) is not { } campaign)
        {
            return $"Nothing was read: no campaign has the id '{campaignId}'. Use listRecords with kind marketingCampaign to find it.";
        }

        var toList = CampaignAudienceKinds.IsMailingList(campaign.AudienceKind);
        var audience = await services.GetRequiredService<CampaignAudienceService>().CountAsync(campaign, caller, cancellationToken);

        switch (audience.Problem)
        {
            case CampaignAudienceProblem.FeatureOff:
                return $"Nothing was read: campaign '{campaign.Name}' goes to a mailing list, and the Mailing Lists feature is off.";

            case CampaignAudienceProblem.NotAllowed:
                return "Nothing was read: you are not allowed to send to mailing lists, so their members aren't counted for you.";

            case CampaignAudienceProblem.Missing:
                return $"Nothing was read: campaign '{campaign.Name}' has no {(toList ? "mailing list" : "segment")}, or it no longer exists. Choose one with saveMarketingCampaign.";
        }

        return Json(new
        {
            campaignId = campaign.ItemId,
            name = campaign.Name,
            status = ToCamel(campaign.Status.ToString()),
            audience = toList ? "mailingList" : "segment",
            segment = toList ? null : new
            {
                id = campaign.SegmentId,
                name = audience.Name,
                customersInSegment = audience.Count,
                customersWhoCanBeEmailed = audience.Reachable,
            },
            mailingList = toList ? new
            {
                id = campaign.MailingListId,
                name = audience.Name,
                isAvailable = audience.IsAvailable,
                subscribedMembers = audience.Count,
            } : null,
            countStoppedAt = audience.IsCapped ? CampaignAudienceService.MaxCounted : (int?)null,
            note = toList
                ? (audience.IsAvailable
                    ? "Members who unsubscribed and opted-out addresses are skipped when the campaign is sent, so fewer may receive it."
                    : "The mailing list is turned off: the campaign can't be sent to it until it is turned on or another is chosen.")
                : "customersWhoCanBeEmailed counts active customers with an email who accept marketing. Opted-out addresses are skipped too when the campaign is sent, so fewer may receive it.",
        });
    }
}
