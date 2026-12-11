using System.Security.Claims;
using CrestApps.OrchardCore.MailingLists;
using CrestApps.OrchardCore.Marketing.Models;
using CrestApps.OrchardCore.Outreach;

namespace CrestApps.OrchardCore.Marketing.Services;

/// <summary>
/// Counts who a campaign would go to now: the customers of its segment and those of them a campaign reaches, or the
/// subscribed members of its mailing list, read through the same Outreach audience its run reads. It counts only and never
/// hands out an address.
/// </summary>
internal sealed class CampaignAudienceService
{
    /// <summary>
    /// The most members of a mailing list counted, as a segment's reachable customers stop at 10,000.
    /// </summary>
    public const int MaxCounted = 10_000;

    private const int PageSize = 500;

    private readonly ISegmentStore _segments;
    private readonly CampaignService _campaignService;
    private readonly IEnumerable<IOutreachAudienceSource> _audienceSources;
    private readonly IEnumerable<IOutreachAudienceProvider> _audienceProviders;

    public CampaignAudienceService(
        ISegmentStore segments,
        CampaignService campaignService,
        IEnumerable<IOutreachAudienceSource> audienceSources,
        IEnumerable<IOutreachAudienceProvider> audienceProviders)
    {
        _segments = segments;
        _campaignService = campaignService;
        _audienceSources = audienceSources;
        _audienceProviders = audienceProviders;
    }

    /// <summary>
    /// Counts the audience of a campaign for a person: a mailing list is counted only while the Mailing Lists feature is
    /// on and for a person who may send to mailing lists.
    /// </summary>
    /// <param name="campaign">The campaign.</param>
    /// <param name="user">The person asking.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The audience and its counts, or why it can't be counted.</returns>
    public async Task<CampaignAudienceCount> CountAsync(Campaign campaign, ClaimsPrincipal user, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(campaign);

        if (!CampaignAudienceKinds.IsMailingList(campaign.AudienceKind))
        {
            if (string.IsNullOrEmpty(campaign.SegmentId) || await _segments.FindByIdAsync(campaign.SegmentId, cancellationToken) is not { } segment)
            {
                return new CampaignAudienceCount { Problem = CampaignAudienceProblem.Missing };
            }

            var (inSegment, reachable) = await _campaignService.CountAsync(segment, cancellationToken);

            return new CampaignAudienceCount
            {
                Name = segment.Name,
                IsAvailable = true,
                Count = inSegment,
                Reachable = reachable,
                IsCapped = inSegment > MaxCounted,
            };
        }

        var mailingLists = CampaignEditorRules.FindMailingLists(_audienceProviders);
        var source = _audienceSources.FirstOrDefault(entry => string.Equals(entry.Name, MailingListsConstants.OutreachAudienceSource, StringComparison.Ordinal));

        if (mailingLists is null || source is null)
        {
            return new CampaignAudienceCount { Problem = CampaignAudienceProblem.FeatureOff };
        }

        if (!await mailingLists.CanSendAsync(user, cancellationToken))
        {
            return new CampaignAudienceCount { Problem = CampaignAudienceProblem.NotAllowed };
        }

        if (string.IsNullOrEmpty(campaign.MailingListId) || await mailingLists.FindAsync(campaign.MailingListId, cancellationToken) is not { } list)
        {
            return new CampaignAudienceCount { Problem = CampaignAudienceProblem.Missing };
        }

        // The same pages the campaign's run reads: the list's subscribed members.
        var run = CampaignService.BuildRun(campaign);
        var count = 0;
        string cursor = null;

        while (count < MaxCounted)
        {
            var page = await source.GetPageAsync(run, cursor, PageSize, cancellationToken);

            count += page.Recipients.Count;

            if (page.Recipients.Count == 0 || string.IsNullOrEmpty(page.NextCursor))
            {
                break;
            }

            cursor = page.NextCursor;
        }

        return new CampaignAudienceCount
        {
            Name = list.DisplayText,
            IsAvailable = list.IsAvailable,
            Count = Math.Min(count, MaxCounted),
            Reachable = Math.Min(count, MaxCounted),
            IsCapped = count >= MaxCounted,
        };
    }
}

/// <summary>
/// Who a campaign would go to now, counted.
/// </summary>
internal sealed class CampaignAudienceCount
{
    /// <summary>
    /// Gets the name of the segment or mailing list.
    /// </summary>
    public string Name { get; init; }

    /// <summary>
    /// Gets whether the audience can be sent to now: a mailing list that is turned off can't.
    /// </summary>
    public bool IsAvailable { get; init; }

    /// <summary>
    /// Gets the customers in the segment, or the subscribed members of the mailing list.
    /// </summary>
    public int Count { get; init; }

    /// <summary>
    /// Gets those a campaign reaches: a segment's active customers with an e-mail who accept marketing, or every
    /// subscribed member of a list. Opted-out addresses are skipped when it is sent, so fewer may receive it.
    /// </summary>
    public int Reachable { get; init; }

    /// <summary>
    /// Gets whether counting stopped at <see cref="CampaignAudienceService.MaxCounted"/>.
    /// </summary>
    public bool IsCapped { get; init; }

    /// <summary>
    /// Gets why the audience wasn't counted, or <see cref="CampaignAudienceProblem.None"/>.
    /// </summary>
    public CampaignAudienceProblem Problem { get; init; }
}

/// <summary>
/// Why a campaign's audience wasn't counted.
/// </summary>
internal enum CampaignAudienceProblem
{
    /// <summary>
    /// It was counted.
    /// </summary>
    None,

    /// <summary>
    /// The campaign has no segment or mailing list, or it no longer exists.
    /// </summary>
    Missing,

    /// <summary>
    /// The campaign goes to a mailing list, and the Mailing Lists feature is off.
    /// </summary>
    FeatureOff,

    /// <summary>
    /// The person may not send to mailing lists.
    /// </summary>
    NotAllowed,
}
