using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Services;
using CrestApps.OrchardCore.Outreach;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Marketing.AI;

/// <summary>
/// Sends a draft or scheduled campaign through the send its page uses (<see cref="CampaignService.QueueSendAsync"/>): it is
/// scheduled when its send time is still to come, otherwise queued for the Marketing background task, whose outreach run
/// asks the consent service before every email, so opted-out addresses are skipped. The audience is a segment's customers
/// or, as the campaign's page allows, a mailing list's members: then the Mailing Lists feature must be on, the list
/// available and the caller allowed to send to mailing lists. Nothing goes out during the call; the answer says "queued"
/// or "scheduled", never "sent".
/// </summary>
internal sealed class SendMarketingCampaignTool : MarketingAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "sendMarketingCampaign";

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "campaignId": {
          "type": "string",
          "description": "The campaign's id, from listRecords with kind marketingCampaign. It must be a draft or scheduled campaign."
        }
      },
      "required": ["campaignId"],
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Starts sending a draft campaign to its audience (every reachable customer of its segment, or every subscribed member of its mailing list), or schedules it when its send time is in the future. Opted-out addresses are skipped. Requires the campaign's sending address and the site's base URL; emails go out in batches and cannot be recalled.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        if (ReadString(arguments, "campaignId") is not { } campaignId)
        {
            return "Nothing was sent: give the campaign's id. Use listRecords with kind marketingCampaign to find it.";
        }

        if (await services.GetRequiredService<ICampaignStore>().FindByIdAsync(campaignId, cancellationToken) is not { } campaign)
        {
            return $"Nothing was sent: no campaign has the id '{campaignId}'. Use listRecords with kind marketingCampaign to find it.";
        }

        if (campaign.Status is not (CampaignStatus.Draft or CampaignStatus.Scheduled))
        {
            return $"Nothing was sent: campaign '{campaign.Name}' is {ToCamel(campaign.Status.ToString())}. Only a draft or scheduled campaign can be sent.";
        }

        if (string.IsNullOrWhiteSpace(campaign.Subject) || string.IsNullOrWhiteSpace(campaign.Body))
        {
            return $"Nothing was sent: campaign '{campaign.Name}' needs a subject and a body. Finish it on the campaign's page.";
        }

        var toList = CampaignAudienceKinds.IsMailingList(campaign.AudienceKind);
        string mailingListName = null;

        if (toList)
        {
            // As the campaign's page: a list only while Mailing Lists is on, for a caller who may send to lists, and only
            // a list that is still available.
            var mailingLists = services.GetServices<IOutreachAudienceProvider>()
                .FirstOrDefault(provider => string.Equals(provider.Name, MailingListsConstants.OutreachAudienceSource, StringComparison.Ordinal));

            if (mailingLists is null)
            {
                return $"Nothing was sent: campaign '{campaign.Name}' goes to a mailing list, and the Mailing Lists feature is off. Choose a segment on the campaign's page.";
            }

            if (!await mailingLists.CanSendAsync(caller, cancellationToken))
            {
                return "Nothing was sent: you are not allowed to send to mailing lists.";
            }

            if (string.IsNullOrEmpty(campaign.MailingListId) ||
                await mailingLists.FindAsync(campaign.MailingListId, cancellationToken) is not { IsAvailable: true } list)
            {
                return $"Nothing was sent: the mailing list of campaign '{campaign.Name}' no longer exists or is turned off. Choose another on the campaign's page.";
            }

            mailingListName = list.DisplayText;
        }
        else if (string.IsNullOrEmpty(campaign.SegmentId) ||
            await services.GetRequiredService<ISegmentStore>().FindByIdAsync(campaign.SegmentId, cancellationToken) is null)
        {
            return $"Nothing was sent: campaign '{campaign.Name}' needs an existing segment. Finish it on the campaign's page.";
        }

        // The outreach run checks every address with the consent service; without one, nobody's opt-out would be honored.
        if (services.GetService<IConsentService>() is null)
        {
            return "Nothing was sent: the site can't check email consent, so opted-out addresses would not be skipped. Turn on consent before sending campaigns.";
        }

        var campaignService = services.GetRequiredService<CampaignService>();

        // As on the campaign's page: an address that can't send bulk mail the way mailbox providers require is refused.
        if (await campaignService.BulkSendProblemAsync(campaign.SenderAddress, cancellationToken) is { } problem)
        {
            return $"Nothing was sent: {problem} The campaign is unchanged.";
        }

        var start = await campaignService.QueueSendAsync(campaign, cancellationToken);

        if (start == CampaignSendStart.NotConfigured)
        {
            return "Nothing was sent: campaigns need an e-mail address to send from and the site's base URL, for the unsubscribe link. Choose the address on the campaign's page. The campaign is unchanged.";
        }

        if (await CommitAsync(services, cancellationToken) is { } error)
        {
            return error;
        }

        var scheduledFor = start == CampaignSendStart.Scheduled ? await LocalTimeAsync(services, campaign.ScheduledUtc) : null;

        return Json(new
        {
            campaignId = campaign.ItemId,
            name = campaign.Name,
            status = ToCamel(campaign.Status.ToString()),
            scheduledFor,
            audience = toList ? "mailingList" : "segment",
            segmentId = toList ? null : campaign.SegmentId,
            mailingListId = toList ? campaign.MailingListId : null,
            mailingList = mailingListName,
            message = start == CampaignSendStart.Scheduled
                ? $"Campaign '{campaign.Name}' is scheduled and starts sending at {scheduledFor}. Nothing has been sent yet; cancelMarketingCampaign stops it."
                : $"Campaign '{campaign.Name}' is queued: the background task starts sending it within about a minute, in batches. Nothing has been sent yet. {(toList ? "Members who unsubscribed" : "Customers who don't accept marketing")} and opted-out addresses are skipped. Emails that go out cannot be recalled; cancelMarketingCampaign stops the rest.",
        });
    }
}
