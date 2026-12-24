using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.Outreach;
using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using CrestApps.Core.Models;
using CrestApps.OrchardCore.Core.Recipes;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Recipes.Models;

namespace CrestApps.OrchardCore.Marketing.Recipes;

/// <summary>
/// Adds or updates marketing campaigns from a <c>MarketingCampaigns</c> recipe step. A campaign is matched by its
/// <c>ItemId</c>, so running a recipe twice adds nothing, and its segment, or its mailing list, must exist.
/// </summary>
/// <remarks>
/// <code>
/// { "name": "MarketingCampaigns", "Campaigns": [ { "ItemId": "...", "Name": "Win back", "SegmentId": "...", "Subject": "We miss you", "Body": "..." } ] }
/// </code>
/// A campaign to a mailing list carries <c>"AudienceKind": "MailingList"</c> and the list's <c>MailingListId</c>, and is
/// imported only while the Mailing Lists feature is on. A recipe never sends email: a new campaign is always a draft,
/// whatever status the recipe carries, and a campaign that is scheduled or has started sending on this site is left as
/// it is.
/// </remarks>
internal sealed class MarketingCampaignsStep : CatalogStoreRecipeStep<Campaign>
{
    public const string StepKey = "MarketingCampaigns";

    public const string EntriesName = "Campaigns";

    private readonly ISegmentStore _segmentStore;
    private readonly IOutreachAudienceProvider _mailingLists;

    internal readonly IStringLocalizer S;

    public MarketingCampaignsStep(
        ICampaignStore store,
        ISegmentStore segmentStore,
        IStringLocalizer<MarketingCampaignsStep> stringLocalizer,
        IEnumerable<IOutreachAudienceProvider> audienceProviders = null)
        : base(StepKey, EntriesName, store)
    {
        _segmentStore = segmentStore;
        S = stringLocalizer;
        _mailingLists = audienceProviders?.FirstOrDefault(provider => string.Equals(provider.Name, MailingListsConstants.OutreachAudienceSource, StringComparison.Ordinal));
    }

    protected override async ValueTask<Campaign> NewAsync(JsonObject token, RecipeExecutionContext context)
    {
        var campaign = await base.NewAsync(token, context);

        if (campaign is not null)
        {
            ResetDelivery(campaign);
        }

        return campaign;
    }

    protected override async ValueTask<Campaign> PrepareUpdateAsync(Campaign entry, JsonObject token)
    {
        // Only a draft takes changes: a scheduled or sending campaign belongs to this site's delivery.
        if (entry.Status != CampaignStatus.Draft)
        {
            return entry;
        }

        var campaign = await base.PrepareUpdateAsync(entry, token);

        ResetDelivery(campaign);

        return campaign;
    }

    protected override void Preparing(Campaign entry, JsonObject token)
    {
        entry.Name = entry.Name?.Trim();
        entry.SenderAddress = string.IsNullOrWhiteSpace(entry.SenderAddress) ? null : entry.SenderAddress.Trim();
        entry.Subject = entry.Subject?.Trim();

        // A campaign that names no audience, as before mailing lists, goes to its segment.
        var toList = CampaignAudienceKinds.IsMailingList(entry.AudienceKind);

        entry.AudienceKind = toList ? CampaignAudienceKinds.MailingList : CampaignAudienceKinds.Segment;

        if (toList)
        {
            entry.SegmentId = null;
        }
        else
        {
            entry.MailingListId = null;
        }
    }

    protected override async ValueTask<ValidationResultDetails> ValidateAsync(Campaign entry)
    {
        var result = new ValidationResultDetails();

        if (string.IsNullOrEmpty(entry.Name))
        {
            result.Fail(new ValidationResult(S["Name the campaign. Only staff see it."]));
        }

        if (CampaignAudienceKinds.IsMailingList(entry.AudienceKind))
        {
            if (_mailingLists is null)
            {
                result.Fail(new ValidationResult(S["The campaign '{0}' goes to a mailing list. Turn on the 'Mailing lists' feature first.", entry.Name]));
            }
            else if (string.IsNullOrEmpty(entry.MailingListId) || await _mailingLists.FindAsync(entry.MailingListId) is null)
            {
                result.Fail(new ValidationResult(S["The campaign '{0}' goes to a mailing list that doesn't exist. Import the mailing lists first.", entry.Name]));
            }
        }
        else if (string.IsNullOrEmpty(entry.SegmentId) || await _segmentStore.FindByIdAsync(entry.SegmentId) is null)
        {
            result.Fail(new ValidationResult(S["The campaign '{0}' goes to a segment that doesn't exist. Import the segments first.", entry.Name]));
        }

        if (string.IsNullOrEmpty(entry.Subject))
        {
            result.Fail(new ValidationResult(S["Write the email's subject."]));
        }

        if (string.IsNullOrWhiteSpace(entry.Body))
        {
            result.Fail(new ValidationResult(S["Write the email."]));
        }

        return result;
    }

    private static void ResetDelivery(Campaign campaign)
    {
        campaign.Status = CampaignStatus.Draft;
        campaign.ScheduledUtc = null;
        campaign.StartedUtc = null;
        campaign.CompletedUtc = null;
        campaign.Cursor = null;
        campaign.Sent = 0;
        campaign.Queued = 0;
        campaign.Skipped = 0;
        campaign.Failed = 0;

        // The outreach run belongs to the site that sent the campaign; it never exists here.
        campaign.OutreachRunId = null;
    }
}
