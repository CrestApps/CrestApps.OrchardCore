using System.Globalization;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Describes decisions with the texts of the reason codes.
/// </summary>
public sealed class OutboundDecisionDescriber : IOutboundDecisionDescriber
{
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundDecisionDescriber"/> class.
    /// </summary>
    /// <param name="localClock">The clock of the signed-in user.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundDecisionDescriber(
        ILocalClock localClock,
        IStringLocalizer<OutboundDecisionDescriber> stringLocalizer)
    {
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<string> DescribeAsync(OutboundDecision decision, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(decision);

        if (decision.IsAllowed)
        {
            return null;
        }

        var reason = DescribeReason(decision.ReasonCode);

        if (decision.NotBeforeUtc is not DateTime notBeforeUtc)
        {
            return reason;
        }

        var local = await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(notBeforeUtc, DateTimeKind.Utc)));
        var now = await _localClock.GetLocalNowAsync();

        return local.Date == now.Date
            ? S["{0} You can try again today from {1}.", reason, local.ToString("t", CultureInfo.CurrentCulture)]
            : S["{0} You can try again from {1}.", reason, local.ToString("g", CultureInfo.CurrentCulture)];
    }

    /// <inheritdoc/>
    public string DescribeReason(string reasonCode)
        => reasonCode switch
        {
            OutboundReasonCodes.Passed => S["The check passed."],
            OutboundReasonCodes.NotApplicable => S["The rule doesn't apply to this contact."],
            OutboundReasonCodes.GateUnavailable => S["The outbound rules can't be checked right now, so the contact isn't made."],
            OutboundReasonCodes.EvidenceUnavailable => S["Something the outbound rules need can't be read right now."],
            OutboundReasonCodes.SourceNotRegistered => S["This way of contacting people isn't known to the outbound rules."],
            OutboundReasonCodes.SourceNotPermitted => S["This way of contacting people can't be used for that purpose."],
            OutboundReasonCodes.NoRules => S["There are no outbound rules to check the contact with."],
            OutboundReasonCodes.NoDestination => S["There is no valid number to contact."],
            OutboundReasonCodes.DestinationNotAllowed => S["This number can't be contacted from here."],
            OutboundReasonCodes.ScreenerRefused => S["Another check of your site doesn't allow the call."],
            OutboundReasonCodes.PlaceUnknown => S["It isn't known where the person is, so the rules of their place can't be checked."],
            OutboundReasonCodes.PlaceNotResearched => S["The rules of the person's place aren't known yet."],
            OutboundReasonCodes.CountryNotCovered => S["The rules of the person's country aren't known."],
            OutboundReasonCodes.RulesNotReviewed => S["Nobody confirmed the outbound rules for the person's place yet."],
            OutboundReasonCodes.RuleExpired => S["The outbound rules for the person's place are due for a review."],
            OutboundReasonCodes.OptedOut => S["The person asked not to be contacted this way."],
            OutboundReasonCodes.PossibleStop => S["The person may have asked not to be contacted. Somebody has to read their message first."],
            OutboundReasonCodes.OnNationalRegistry => S["The number is on a national do-not-call registry."],
            OutboundReasonCodes.OnOwnList => S["The number is on your do-not-call list."],
            OutboundReasonCodes.RegistryCopyTooOld => S["The copy of the do-not-call registry is too old."],
            OutboundReasonCodes.RegistryNotCovered => S["The copy of the do-not-call registry doesn't cover the number's area code."],
            OutboundReasonCodes.RegistryNotSetUp => S["No do-not-call registry is set up for the person's country."],
            OutboundReasonCodes.OutsideHours => S["It's outside the hours in which the person can be contacted."],
            OutboundReasonCodes.ClosedDay => S["The person can't be contacted on this day."],
            OutboundReasonCodes.OutsideOwnHours => S["It's outside your own contact hours."],
            OutboundReasonCodes.ConsentMissing => S["The person hasn't agreed to be contacted this way."],
            OutboundReasonCodes.ConsentTooWeak => S["The person's consent isn't strong enough for this contact."],
            OutboundReasonCodes.ConsentForAnotherSeller => S["The person's consent is for another seller."],
            OutboundReasonCodes.ConsentForAnotherChannel => S["The person's consent is for another channel."],
            OutboundReasonCodes.ConsentForAnotherPurpose => S["The person's consent is for another purpose."],
            OutboundReasonCodes.ConsentLacksTechnology => S["The person's consent doesn't cover automated or AI calls."],
            OutboundReasonCodes.ConsentEnded => S["The person's consent has ended."],
            OutboundReasonCodes.ConsentRevoked => S["The person took their consent back."],
            OutboundReasonCodes.TooManyAttempts => S["The person was contacted too often already."],
            OutboundReasonCodes.AbandonmentTooHigh => S["Too many of the campaign's calls were abandoned."],
            OutboundReasonCodes.CampaignAttemptsUsed => S["All of the campaign's attempts were used."],
            OutboundReasonCodes.CampaignPause => S["The campaign waits before it tries again."],
            OutboundReasonCodes.NumberNotInService => S["The number isn't in service."],
            OutboundReasonCodes.CallerIdNotOwned => S["The number shown to the person isn't one of yours."],
            OutboundReasonCodes.CallerIdMissing => S["There is no number to show to the person."],
            OutboundReasonCodes.SenderNotRegistered => S["The number the text is sent from isn't registered for texts."],
            OutboundReasonCodes.NumberReassigned => S["The number may belong to somebody else now."],
            OutboundReasonCodes.CallbackTooOld => S["The person asked for the call too long ago."],
            OutboundReasonCodes.CallbackNotRequested => S["The person didn't ask for a call to this number."],
            OutboundReasonCodes.AttemptAlreadyUsed => S["This contact was made already."],
            OutboundReasonCodes.AttemptNotFound => S["The contact can't be found in the outbound decisions."],
            _ => reasonCode,
        };
}
