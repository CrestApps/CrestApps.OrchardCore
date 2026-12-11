using System.Security.Claims;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Marketing.ViewModels;
using CrestApps.OrchardCore.Outreach;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Marketing.Services;

/// <summary>
/// The rules of a campaign that the campaign editor checks, for the admin page and the <c>saveMarketingCampaign</c> AI
/// tool alike: a name, one of the business's e-mail addresses to send from, a subject and a body, and an audience that is
/// an existing segment or, while the Mailing Lists feature is on and the person may send to mailing lists, an enabled
/// mailing list.
/// </summary>
public sealed class CampaignEditorRules
{
    private readonly ISegmentStore _segments;
    private readonly CampaignService _campaignService;
    private readonly IOutreachAudienceProvider _mailingLists;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    public CampaignEditorRules(
        ISegmentStore segments,
        CampaignService campaignService,
        IEnumerable<IOutreachAudienceProvider> audienceProviders,
        ILocalClock localClock,
        IStringLocalizer<CampaignEditorRules> stringLocalizer)
    {
        _segments = segments;
        _campaignService = campaignService;

        // Mailing lists are an audience only while the Mailing Lists feature, which provides it, is on.
        _mailingLists = FindMailingLists(audienceProviders);
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Returns the mailing lists audience, or <see langword="null"/> while the Mailing Lists feature is off.
    /// </summary>
    /// <param name="audienceProviders">The audience providers of the site.</param>
    public static IOutreachAudienceProvider FindMailingLists(IEnumerable<IOutreachAudienceProvider> audienceProviders)
        => (audienceProviders ?? []).FirstOrDefault(provider => string.Equals(provider.Name, MailingListsConstants.OutreachAudienceSource, StringComparison.Ordinal));

    /// <summary>
    /// Checks the values of a campaign's editor for the person saving it.
    /// </summary>
    /// <param name="model">The values.</param>
    /// <param name="user">The person saving the campaign, whose right to send to mailing lists is checked.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The field names and messages of the values that are not valid.</returns>
    public async Task<IReadOnlyList<(string Field, string Message)>> ValidateAsync(CampaignEditViewModel model, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(model);

        var errors = new List<(string, string)>();

        if (string.IsNullOrWhiteSpace(model.Name))
        {
            errors.Add((nameof(model.Name), S["Name the campaign. Only staff see it."]));
        }

        // The address is kept as the e-mail channel knows it, so the campaign is sent from it as long as it exists.
        if (await _campaignService.FindSenderAddressAsync(model.SenderAddress) is null)
        {
            errors.Add((nameof(model.SenderAddress), S["Choose the e-mail address the campaign is sent from."]));
        }

        if (CampaignAudienceKinds.IsMailingList(model.AudienceKind))
        {
            // Only an enabled list, while the Mailing Lists feature is on, can be chosen.
            if (_mailingLists is null)
            {
                errors.Add((nameof(model.AudienceKind), S["Campaigns go to a mailing list only while the Mailing Lists feature is on. Choose a segment."]));
            }
            else if (!await _mailingLists.CanSendAsync(user, cancellationToken))
            {
                errors.Add((nameof(model.AudienceKind), S["You are not allowed to send to mailing lists. Choose a segment."]));
            }
            else if (string.IsNullOrEmpty(model.MailingListId) || await _mailingLists.FindAsync(model.MailingListId, cancellationToken) is not { IsAvailable: true })
            {
                errors.Add((nameof(model.MailingListId), S["Choose the mailing list it goes to."]));
            }
        }
        else if (string.IsNullOrEmpty(model.SegmentId) || await _segments.FindByIdAsync(model.SegmentId, cancellationToken) is null)
        {
            errors.Add((nameof(model.SegmentId), S["Choose the segment it goes to."]));
        }

        if (string.IsNullOrWhiteSpace(model.Subject))
        {
            errors.Add((nameof(model.Subject), S["Write the email's subject."]));
        }

        if (string.IsNullOrWhiteSpace(model.Body))
        {
            errors.Add((nameof(model.Body), S["Write the email."]));
        }

        return errors;
    }

    /// <summary>
    /// Copies the values of a campaign's editor, checked by <see cref="ValidateAsync"/>, onto the campaign: the sending
    /// address as the e-mail channel knows it, the audience's segment or list only, and the send time converted from the
    /// site's (or the user's) time zone.
    /// </summary>
    /// <param name="model">The values.</param>
    /// <param name="campaign">The campaign.</param>
    public async Task ApplyAsync(CampaignEditViewModel model, Campaign campaign)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(campaign);

        var toList = CampaignAudienceKinds.IsMailingList(model.AudienceKind);
        var sender = await _campaignService.FindSenderAddressAsync(model.SenderAddress);

        campaign.Name = model.Name?.Trim();
        campaign.AudienceKind = toList ? CampaignAudienceKinds.MailingList : CampaignAudienceKinds.Segment;
        campaign.SegmentId = toList ? null : model.SegmentId;
        campaign.MailingListId = toList ? model.MailingListId : null;
        campaign.SenderAddress = sender?.Value?.Trim() ?? model.SenderAddress?.Trim();
        campaign.Subject = model.Subject?.Trim();
        campaign.Body = model.Body;
        campaign.ScheduledUtc = model.ScheduledLocal is { } local ? await _localClock.ConvertToUtcAsync(local) : null;
    }
}
