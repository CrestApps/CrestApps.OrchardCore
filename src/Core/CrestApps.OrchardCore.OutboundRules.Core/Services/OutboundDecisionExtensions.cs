using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Says when work that isn't allowed now is worth another try.
/// </summary>
public static class OutboundDecisionExtensions
{
    // Something the site can repair, such as a rule nobody confirmed, is looked at again after this time.
    private static readonly TimeSpan _repairableRetryDelay = TimeSpan.FromHours(1);

    private static readonly HashSet<string> _finalReasons = new(StringComparer.Ordinal)
    {
        OutboundReasonCodes.NoDestination,
        OutboundReasonCodes.DestinationNotAllowed,
        OutboundReasonCodes.ScreenerRefused,
        OutboundReasonCodes.OptedOut,
        OutboundReasonCodes.OnOwnList,
        OutboundReasonCodes.OnNationalRegistry,
        OutboundReasonCodes.ConsentRevoked,
        OutboundReasonCodes.NumberReassigned,
        OutboundReasonCodes.NumberNotInService,
        OutboundReasonCodes.CampaignAttemptsUsed,
        OutboundReasonCodes.CallbackTooOld,
        OutboundReasonCodes.CallbackNotRequested,
        OutboundReasonCodes.AttemptAlreadyUsed,
    };

    /// <summary>
    /// Returns when to ask again, or <see langword="null"/> when the contact is allowed or the answer won't change.
    /// </summary>
    /// <param name="decision">The decision.</param>
    public static DateTime? GetRetryUtc(this OutboundDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);

        if (decision.IsAllowed)
        {
            return null;
        }

        return decision.NotBeforeUtc ??
            (_finalReasons.Contains(decision.ReasonCode ?? string.Empty) ? null : decision.DecidedUtc + _repairableRetryDelay);
    }
}
