using System.Globalization;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;

/// <summary>
/// Gives how often a record was dialed, when it may be dialed again, and whether its number is in service.
/// </summary>
public sealed class CampaignAttemptsFactSource : IOutboundFactSource
{
    private readonly DialerProfileReader _profiles;
    private readonly IOmnichannelActivityManager _activityManager;
    private readonly IInteractionManager _interactionManager;
    private readonly INotInServiceNumberService _notInServiceNumbers;

    /// <summary>
    /// Initializes a new instance of the <see cref="CampaignAttemptsFactSource"/> class.
    /// </summary>
    /// <param name="profiles">Reads the dialer profile.</param>
    /// <param name="activityManager">Reads the record.</param>
    /// <param name="interactionManager">Reads the record's last call.</param>
    /// <param name="notInServiceNumbers">Knows the numbers that are not in service.</param>
    public CampaignAttemptsFactSource(
        DialerProfileReader profiles,
        IOmnichannelActivityManager activityManager,
        IInteractionManager interactionManager,
        INotInServiceNumberService notInServiceNumbers)
    {
        _profiles = profiles;
        _activityManager = activityManager;
        _interactionManager = interactionManager;
        _notInServiceNumbers = notInServiceNumbers;
    }

    /// <inheritdoc/>
    public IReadOnlyCollection<string> Keys { get; } =
    [
        OutboundFactKeys.CampaignAttempts,
    ];

    /// <inheritdoc/>
    public async Task<IReadOnlyCollection<OutboundFact>> CollectAsync(OutboundFactContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var request = context.Request;

        // A person who dials a number by hand decides that themselves; the campaign's rules are for the campaign's calls.
        if (!CampaignRules.AppliesTo(request))
        {
            return
            [
                OutboundFact.Unknown(OutboundFactKeys.CampaignAttempts, OutboundReasonCodes.NotApplicable),
            ];
        }

        var fact = new CampaignAttemptsFact
        {
            IsNotInService = request.Destination.HasValue &&
                await _notInServiceNumbers.IsNotInServiceAsync(request.Destination.Value, cancellationToken),
        };

        if (request.Properties.TryGetValue(ContactCenterOutboundProperties.AttemptNumber, out var text) &&
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var attemptNumber))
        {
            fact.Made = Math.Max(0, attemptNumber - 1);
        }

        if (string.IsNullOrEmpty(request.DialerProfileId) || string.IsNullOrEmpty(request.SubjectId))
        {
            return [OutboundFact.Known(OutboundFactKeys.CampaignAttempts, fact)];
        }

        var profile = await _profiles.FindAsync(request.DialerProfileId, cancellationToken);
        var activity = await _activityManager.FindByIdAsync(request.SubjectId, cancellationToken);

        if (profile is null || activity is null)
        {
            return
            [
                OutboundFact.Unavailable(OutboundFactKeys.CampaignAttempts, profile is null ? "dialer-profile" : "activity"),
            ];
        }

        fact.Maximum = DialerAttemptLimit.Resolve(activity, profile);

        if (profile.RetryDelayMinutes > 0)
        {
            var last = await _interactionManager.FindByActivityIdAsync(activity.ItemId, cancellationToken);

            fact.PauseEndsUtc = last?.EndedUtc?.AddMinutes(profile.RetryDelayMinutes);
        }

        return [OutboundFact.Known(OutboundFactKeys.CampaignAttempts, fact)];
    }
}
