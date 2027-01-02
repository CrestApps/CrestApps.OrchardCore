using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;

/// <summary>
/// Gives how many of a campaign's answered calls were abandoned, and whether the dialer profile's own limit is reached.
/// </summary>
public sealed class AbandonmentFactSource : IOutboundFactSource
{
    // More than any rule looks back: thirty days in the United States, and a calendar month in Canada.
    private const int DaysRead = 62;

    private readonly DialerProfileReader _profiles;
    private readonly IDialerAbandonmentPolicyService _policy;
    private readonly IDialerCampaignAnswerReader _answers;

    /// <summary>
    /// Initializes a new instance of the <see cref="AbandonmentFactSource"/> class.
    /// </summary>
    /// <param name="profiles">Reads the dialer profile.</param>
    /// <param name="policy">Judges the profile's own limit.</param>
    /// <param name="answers">Counts the campaign's answered and abandoned calls.</param>
    public AbandonmentFactSource(
        DialerProfileReader profiles,
        IDialerAbandonmentPolicyService policy,
        IDialerCampaignAnswerReader answers)
    {
        _profiles = profiles;
        _policy = policy;
        _answers = answers;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Keys { get; } =
    [
        OutboundFactKeys.Abandonment,
    ];

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var request = context.Request;

        if (!AbandonmentRule.AppliesTo(request))
        {
            return
            [
                OutboundFact.Unknown(OutboundFactKeys.Abandonment, OutboundReasonCodes.NotApplicable),
            ];
        }

        var profile = await _profiles.FindAsync(request.DialerProfileId, cancellationToken);

        if (profile is null)
        {
            return
            [
                OutboundFact.Unavailable(OutboundFactKeys.Abandonment, "dialer-profile"),
            ];
        }

        var own = await _policy.EvaluateAsync(profile, cancellationToken);
        var fact = new AbandonmentFact
        {
            CampaignId = request.CampaignId,
            AgentIsWaiting = request.Properties.TryGetValue(ContactCenterOutboundProperties.AgentIsWaiting, out var isWaiting) &&
                bool.TryParse(isWaiting, out var waiting) && waiting,
            IsOwnLimitReached = !own.IsPermitted,
            OwnLimitDetail = own.Description,
        };

        if (!string.IsNullOrEmpty(request.CampaignId))
        {
            var days = await _answers.GetDaysAsync(
                request.CampaignId,
                DateOnly.FromDateTime(context.NowUtc).AddDays(-DaysRead),
                cancellationToken);

            fact.Days = [.. days];
        }

        return [OutboundFact.Known(OutboundFactKeys.Abandonment, fact)];
    }
}
