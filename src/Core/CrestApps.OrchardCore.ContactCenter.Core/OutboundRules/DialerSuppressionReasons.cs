using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.OutboundRules;

namespace CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;

/// <summary>
/// Translates the reason of the outbound rules to the one the dialer files a held-back call under.
/// </summary>
public static class DialerSuppressionReasons
{
    /// <summary>
    /// Returns the dialer's reason.
    /// </summary>
    /// <param name="reasonCode">The code of the outbound rules.</param>
    public static DialerSuppressionReason FromCode(string reasonCode)
        => reasonCode switch
        {
            OutboundReasonCodes.NoDestination => DialerSuppressionReason.NoDestination,
            OutboundReasonCodes.DestinationNotAllowed or
                OutboundReasonCodes.ScreenerRefused => DialerSuppressionReason.DestinationNotAllowed,
            OutboundReasonCodes.CampaignAttemptsUsed => DialerSuppressionReason.MaxAttemptsReached,
            OutboundReasonCodes.CampaignPause => DialerSuppressionReason.RetryCoolDown,
            OutboundReasonCodes.NumberNotInService => DialerSuppressionReason.NumberNotInService,
            OutboundReasonCodes.OptedOut or OutboundReasonCodes.OnOwnList => DialerSuppressionReason.DoNotCall,
            OutboundReasonCodes.PossibleStop => DialerSuppressionReason.PossibleStopRequest,
            OutboundReasonCodes.OnNationalRegistry => DialerSuppressionReason.NationalDoNotCallRegistry,
            OutboundReasonCodes.OutsideHours or
                OutboundReasonCodes.ClosedDay or
                OutboundReasonCodes.OutsideOwnHours => DialerSuppressionReason.OutsideCallingWindow,
            OutboundReasonCodes.AbandonmentTooHigh => DialerSuppressionReason.AbandonmentRateExceeded,
            OutboundReasonCodes.TooManyAttempts => DialerSuppressionReason.ContactedTooOften,
            OutboundReasonCodes.ConsentMissing or
                OutboundReasonCodes.ConsentTooWeak or
                OutboundReasonCodes.ConsentForAnotherSeller or
                OutboundReasonCodes.ConsentForAnotherChannel or
                OutboundReasonCodes.ConsentForAnotherPurpose or
                OutboundReasonCodes.ConsentLacksTechnology or
                OutboundReasonCodes.ConsentEnded or
                OutboundReasonCodes.ConsentRevoked or
                OutboundReasonCodes.NumberReassigned => DialerSuppressionReason.ConsentMissing,
            OutboundReasonCodes.PlaceUnknown or
                OutboundReasonCodes.PlaceNotResearched or
                OutboundReasonCodes.CountryNotCovered or
                OutboundReasonCodes.RulesNotReviewed or
                OutboundReasonCodes.RuleExpired or
                OutboundReasonCodes.NoRules => DialerSuppressionReason.CallingRulesNotConfirmed,
            OutboundReasonCodes.CallerIdNotOwned or
                OutboundReasonCodes.CallerIdMissing => DialerSuppressionReason.CallerIdNotAllowed,
            OutboundReasonCodes.CallbackTooOld or
                OutboundReasonCodes.CallbackNotRequested => DialerSuppressionReason.CallbackExpired,

            // Everything else means that something the decision needs couldn't be read.
            _ => DialerSuppressionReason.ComplianceScreeningUnavailable,
        };
}
