using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Services;
using CrestApps.OrchardCore.Marketing.ViewModels;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Marketing.AI;

/// <summary>
/// Creates a draft campaign or changes a draft or scheduled one, as the campaign's page saves it: its name, its audience
/// (a segment's customers or, while the Mailing Lists feature is on and the caller may send to mailing lists, a mailing
/// list's members), the business's e-mail address it is sent from, its subject, its HTML and Liquid body and its send time,
/// checked by the campaign editor's rules (<see cref="CampaignEditorRules"/>), which the page shares. A value that is left
/// out keeps its value. Saving makes the campaign a draft, as the page's Save does, so a scheduled campaign is no longer
/// scheduled until it is sent again. It never sends: <c>sendMarketingCampaign</c> does.
/// </summary>
/// <remarks>
/// The campaign kind is not written through <c>saveRecord</c>: its page's Save, Send and Test buttons, audience pickers and
/// status make it a dedicated tool, which the <c>marketingCampaign</c> kind names (<c>ReadOnly(saveWith)</c>).
/// </remarks>
internal sealed class SaveMarketingCampaignTool : MarketingAIToolBase
{
    /// <summary>
    /// The name of the tool.
    /// </summary>
    public const string TheName = "saveMarketingCampaign";

    private const string Refused = "Nothing was saved";

    private const string NoSendTime = "none";

    private static readonly string[] _localFormats = ["yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss"];

    private static readonly JsonElement _jsonSchema = Schema(
    """
    {
      "type": "object",
      "properties": {
        "campaignId": {
          "type": "string",
          "description": "The id of the draft or scheduled campaign to change, from listRecords with kind marketingCampaign. Leave it out to create a draft campaign."
        },
        "name": {
          "type": "string",
          "description": "The campaign's name, which only staff see, such as Winter sale."
        },
        "audience": {
          "type": "string",
          "enum": ["segment", "mailingList"],
          "description": "Who it goes to: a segment's customers who accept marketing, or a mailing list's subscribed members (only while Mailing Lists is on, for someone who may send to mailing lists)."
        },
        "segmentId": {
          "type": "string",
          "description": "The segment it goes to when the audience is segment, from listRecords with kind marketingSegment."
        },
        "mailingListId": {
          "type": "string",
          "description": "The enabled mailing list it goes to when the audience is mailingList."
        },
        "senderAddress": {
          "type": "string",
          "description": "The business's e-mail address it is sent from. A new campaign is sent from the business's first address when none is given."
        },
        "subject": {
          "type": "string",
          "description": "The email's subject, with Liquid such as {{ Customer.FirstName }}."
        },
        "body": {
          "type": "string",
          "description": "The email's HTML body, with Liquid: {{ Customer.FirstName }}, {{ Recipient.Name }}, {{ StoreName }} and {{ UnsubscribeUrl }}. The unsubscribe link is added at the end when the body has none."
        },
        "sendAt": {
          "type": "string",
          "description": "When to start sending once it is sent, in the store's time zone, such as 2026-12-24T09:00; none removes the time, so it goes out at once when sent."
        }
      },
      "additionalProperties": false
    }
    """);

    /// <inheritdoc/>
    public override string Name => TheName;

    /// <inheritdoc/>
    public override string Description => "Creates a draft email campaign or changes a draft or scheduled one: name, audience (segment or mailing list), segment or mailing list, sending address, subject, Liquid body and send time. Values left out keep their value. Saving makes it a draft: a scheduled campaign must be sent again. It never sends.";

    /// <inheritdoc/>
    public override JsonElement JsonSchema => _jsonSchema;

    /// <inheritdoc/>
    protected override async Task<object> InvokeAsync(AIFunctionArguments arguments, IServiceProvider services, ClaimsPrincipal caller, CancellationToken cancellationToken)
    {
        var audience = ReadString(arguments, "audience");

        if (audience is not null && !string.Equals(audience, "segment", StringComparison.OrdinalIgnoreCase) && !string.Equals(audience, "mailingList", StringComparison.OrdinalIgnoreCase))
        {
            return $"{Refused}: the audience is segment or mailingList.";
        }

        var sendAt = ReadString(arguments, "sendAt");
        DateTime? sendAtLocal = null;

        if (sendAt is not null && !string.Equals(sendAt, NoSendTime, StringComparison.OrdinalIgnoreCase))
        {
            if (!DateTime.TryParseExact(sendAt, _localFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                return $"{Refused}: give the send time in the store's time zone, such as 2026-12-24T09:00, or none to remove it.";
            }

            sendAtLocal = DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified);
        }

        var campaigns = services.GetRequiredService<ICampaignStore>();
        var clock = services.GetRequiredService<IClock>();
        var campaignId = ReadString(arguments, "campaignId");
        Campaign campaign;

        if (campaignId is null)
        {
            campaign = new Campaign { ItemId = IdGenerator.GenerateId(), CreatedUtc = clock.UtcNow, CreatedBy = caller.Identity?.Name };
        }
        else if (await campaigns.FindByIdAsync(campaignId, cancellationToken) is not { } found)
        {
            return $"{Refused}: no campaign has the id '{campaignId}'. Use listRecords with kind marketingCampaign to find it, or leave campaignId out to create one.";
        }
        else if (found.Status is not (CampaignStatus.Draft or CampaignStatus.Scheduled))
        {
            return $"{Refused}: campaign '{found.Name}' is {ToCamel(found.Status.ToString())}. Only a draft or scheduled campaign can change.";
        }
        else
        {
            campaign = found;
        }

        var isNew = campaignId is null;
        var wasScheduled = campaign.Status == CampaignStatus.Scheduled;
        var campaignService = services.GetRequiredService<CampaignService>();
        var model = await ReadCurrentAsync(services, campaign);

        model.Name = ReadString(arguments, "name") ?? model.Name;
        model.SegmentId = ReadString(arguments, "segmentId") ?? model.SegmentId;
        model.MailingListId = ReadString(arguments, "mailingListId") ?? model.MailingListId;
        model.SenderAddress = ReadString(arguments, "senderAddress") ?? model.SenderAddress;
        model.Subject = ReadString(arguments, "subject") ?? model.Subject;
        model.Body = ReadString(arguments, "body") ?? model.Body;

        if (audience is not null)
        {
            model.AudienceKind = string.Equals(audience, "mailingList", StringComparison.OrdinalIgnoreCase) ? CampaignAudienceKinds.MailingList : CampaignAudienceKinds.Segment;
        }

        if (sendAt is not null)
        {
            model.ScheduledLocal = sendAtLocal;
        }

        // A new campaign is sent from the business's only address, or its first one, as on its page.
        if (isNew && string.IsNullOrEmpty(model.SenderAddress) && (await campaignService.ListSenderAddressesAsync()) is [var first, ..])
        {
            model.SenderAddress = first.Value;
        }

        var rules = services.GetRequiredService<CampaignEditorRules>();
        var errors = await rules.ValidateAsync(model, caller, cancellationToken);

        if (errors.Count > 0)
        {
            var message = $"{Refused}: {string.Join(" ", errors.Select(error => error.Message))}";

            if (errors.Any(error => error.Field == nameof(CampaignEditViewModel.SenderAddress)))
            {
                var senders = await campaignService.ListSenderAddressesAsync();

                message += senders.Count == 0
                    ? " The business has no e-mail address to send from yet: add one to the Email Messaging Channel."
                    : $" It can be sent from: {string.Join(", ", senders.Select(sender => sender.Value))}.";
            }

            return message;
        }

        await rules.ApplyAsync(model, campaign);

        // Saving keeps a campaign a draft until it's sent again, as its page's Save does.
        campaign.Status = CampaignStatus.Draft;

        if (isNew)
        {
            await campaigns.CreateAsync(campaign, cancellationToken);
        }
        else
        {
            campaign.ModifiedUtc = clock.UtcNow;
            await campaigns.UpdateAsync(campaign, cancellationToken);
        }

        if (await CommitAsync(services, cancellationToken) is { } error)
        {
            return error;
        }

        var toList = CampaignAudienceKinds.IsMailingList(campaign.AudienceKind);
        var notes = new List<string>();

        if (wasScheduled)
        {
            notes.Add("It was scheduled and is now a draft: send it again with sendMarketingCampaign to schedule it.");
        }

        if (campaign.ScheduledUtc is { } scheduled && scheduled <= clock.UtcNow)
        {
            notes.Add("Its send time has passed, so sendMarketingCampaign starts sending it at once.");
        }

        if (await campaignService.BulkSendProblemAsync(campaign.SenderAddress, cancellationToken) is { } problem)
        {
            notes.Add($"It can't be sent yet: {problem}");
        }

        return Json(new
        {
            campaignId = campaign.ItemId,
            name = campaign.Name,
            created = isNew,
            status = ToCamel(campaign.Status.ToString()),
            audience = toList ? "mailingList" : "segment",
            segmentId = campaign.SegmentId,
            mailingListId = campaign.MailingListId,
            senderAddress = campaign.SenderAddress,
            subject = campaign.Subject,
            bodyLength = campaign.Body?.Length ?? 0,
            sendAt = await LocalTimeAsync(services, campaign.ScheduledUtc),
            notes = notes.Count > 0 ? notes : null,
            message = $"Campaign '{campaign.Name}' was saved as a draft. Nothing was sent: check it with previewMarketingCampaign or sendMarketingCampaignTest, then send it with sendMarketingCampaign.",
            adminPath = GetAdminPath(services, "CampaignsEdit", new { area = MarketingConstants.Feature, itemId = campaign.ItemId }),
        });
    }

    // The campaign's values as its editor shows them, the send time in the store's time zone.
    private static async Task<CampaignEditViewModel> ReadCurrentAsync(IServiceProvider services, Campaign campaign)
    {
        DateTime? scheduledLocal = null;

        if (campaign.ScheduledUtc is { } scheduled && services.GetService<ILocalClock>() is { } localClock)
        {
            scheduledLocal = (await localClock.ConvertToLocalAsync(DateTime.SpecifyKind(scheduled, DateTimeKind.Utc))).DateTime;
        }

        return new CampaignEditViewModel
        {
            Name = campaign.Name,
            AudienceKind = CampaignAudienceKinds.IsMailingList(campaign.AudienceKind) ? CampaignAudienceKinds.MailingList : CampaignAudienceKinds.Segment,
            SegmentId = campaign.SegmentId,
            MailingListId = campaign.MailingListId,
            SenderAddress = campaign.SenderAddress,
            Subject = campaign.Subject,
            Body = campaign.Body,
            ScheduledLocal = scheduledLocal,
        };
    }
}
