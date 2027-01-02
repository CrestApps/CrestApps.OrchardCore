using System.Globalization;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Grants;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Data.Parameters;
using CrestApps.OrchardCore.OutboundRules.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Says in words what the values of a rule are, so that a person can compare them with the law.
/// </summary>
public sealed class OutboundRuleTexts
{
    private readonly OutboundRuleNames _names;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRuleTexts"/> class.
    /// </summary>
    /// <param name="names">The names of the parts of a rule.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundRuleTexts(
        OutboundRuleNames names,
        IStringLocalizer<OutboundRuleTexts> stringLocalizer)
    {
        _names = names;
        S = stringLocalizer;
    }

    /// <summary>
    /// Describes the contacts a rule applies to, one line for each limit.
    /// </summary>
    /// <param name="scope">The scope.</param>
    public IReadOnlyList<string> DescribeScope(OutboundRuleScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var lines = new List<string>
        {
            scope.Channels.Length == 0
                ? S["Calls and texts"]
                : string.Join(", ", scope.Channels.Select(DescribeChannels)),
            scope.Purposes.Length == 0
                ? S["Any purpose"]
                : string.Join(", ", scope.Purposes.Select(_names.DescribePurpose)),
        };

        if (scope.ExceptPurposes.Length > 0)
        {
            lines.Add(S["Not for: {0}", string.Join(", ", scope.ExceptPurposes.Select(_names.DescribePurpose))]);
        }

        if (scope.Technologies.Length > 0)
        {
            lines.Add(S["Only when made this way: {0}", string.Join("; ", scope.Technologies.Select(_names.DescribeTechnology))]);
        }

        if (scope.ExemptionsNotApplied.Length > 0)
        {
            lines.Add(S["Exemptions in the law that aren't used here: {0}", string.Join("; ", scope.ExemptionsNotApplied)]);
        }

        return lines;
    }

    /// <summary>
    /// Describes what a version of a rule sets, one line for each value.
    /// </summary>
    /// <param name="family">The rule's family.</param>
    /// <param name="version">The version.</param>
    public IReadOnlyList<string> DescribeVersion(string family, OutboundRuleVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);

        return family switch
        {
            OutboundRuleFamilies.Hours => [.. DescribeHours(version.GetParameters<HoursParameters>())],
            OutboundRuleFamilies.Consent => [.. DescribeConsent(version.GetParameters<ConsentParameters>())],
            OutboundRuleFamilies.Registry => [.. DescribeRegistry(version.GetParameters<RegistryParameters>())],
            OutboundRuleFamilies.Frequency => [DescribeFrequency(version.GetParameters<FrequencyParameters>())],
            OutboundRuleFamilies.Abandonment => [.. DescribeAbandonment(version.GetParameters<AbandonmentParameters>())],
            OutboundRuleFamilies.Voice => [.. DescribeVoice(version.GetParameters<VoiceParameters>())],
            OutboundRuleFamilies.Recording => [DescribeRecording(version.GetParameters<RecordingParameters>())],
            OutboundRuleFamilies.Revocation => [.. DescribeRevocation(version.GetParameters<RevocationParameters>())],
            OutboundRuleFamilies.MessageContent => [.. DescribeContent(version.GetParameters<MessageContentParameters>())],
            OutboundRuleFamilies.CallerId => [.. DescribeCallerId(version.GetParameters<CallerIdParameters>())],
            OutboundRuleFamilies.Registration => [S["When the carrier can't be asked, its last answer counts for {0} hours.", version.GetParameters<RegistrationParameters>().LastKnownHours]],
            OutboundRuleFamilies.ReassignedNumber => [.. DescribeReassigned(version.GetParameters<ReassignedNumberParameters>())],
            OutboundRuleFamilies.RequestedCallback => [S["A callback counts as asked for during {0} days.", version.GetParameters<RequestedCallbackParameters>().MaximumDays]],
            _ => [],
        };
    }

    private string DescribeChannels(string channel)
        => channel switch
        {
            ConsentChannels.Phone => S["Calls"],
            ConsentChannels.Sms => S["Texts"],
            _ => channel,
        };

    private IEnumerable<string> DescribeHours(HoursParameters hours)
    {
        foreach (var window in hours.Windows)
        {
            yield return S["{0}: from {1} to {2} at the person's place", DescribeDays(window.Days), Time(window.Opens), Time(window.Closes)];
        }

        DayOfWeek[] closed = [.. Enum.GetValues<DayOfWeek>().Except(hours.Windows.SelectMany(window => window.Days))];

        if (closed.Length > 0 && hours.Windows.Length > 0)
        {
            yield return S["Not at all on: {0}", DescribeDays(closed)];
        }

        if (hours.ClosedOnHolidays)
        {
            yield return S["Not at all on the place's legal holidays"];
        }

        foreach (var waiver in hours.WaivedBy)
        {
            yield return S["The hours don't count with: {0}", DescribeWaiver(waiver)];
        }
    }

    private IEnumerable<string> DescribeConsent(ConsentParameters consent)
    {
        yield return S["Needs: {0}", DescribeKind(consent.Kind)];

        if (consent.NamesTechnology)
        {
            yield return S["The wording names how the person is contacted, such as an artificial voice."];
        }

        foreach (var (basis, months) in consent.ImpliedMonths)
        {
            yield return S["{0}: counts as consent for {1} months", DescribeBasis(basis), months];
        }
    }

    private IEnumerable<string> DescribeRegistry(RegistryParameters registry)
    {
        yield return S["Checked against the national list of: {0}", _names.DescribePlace(registry.Registry)];
        yield return S["The copy of the list is at most {0} days old.", registry.MaximumCopyDays];

        foreach (var waiver in registry.WaivedBy)
        {
            yield return S["A listed number can be contacted with: {0}", DescribeWaiver(waiver)];
        }
    }

    private string DescribeFrequency(FrequencyParameters frequency)
        => frequency.SameTopicOnly
            ? S["At most {0} contacts about the same subject in {1} hours", frequency.MaximumAttempts, frequency.WindowHours]
            : S["At most {0} contacts in {1} hours", frequency.MaximumAttempts, frequency.WindowHours];

    private IEnumerable<string> DescribeAbandonment(AbandonmentParameters abandonment)
    {
        var percent = abandonment.MaximumPercent.ToString("0.##", CultureInfo.CurrentCulture);

        yield return abandonment.PerCalendarMonth
            ? S["At most {0}% of the answered calls of a campaign reach nobody in a calendar month.", percent]
            : S["At most {0}% of the answered calls of a campaign reach nobody in {1} days.", percent, abandonment.WindowDays];
        yield return S["An agent is there within {0} seconds of the greeting.", abandonment.ConnectWithinSeconds];
        yield return S["An unanswered call rings for at least {0} seconds.", abandonment.MinimumRingSeconds];

        if (abandonment.MessageRequired)
        {
            yield return S["A call that reaches nobody plays a message that says who called."];
        }
    }

    private IEnumerable<string> DescribeVoice(VoiceParameters voice)
    {
        if (voice.DiscloseArtificialVoice)
        {
            yield return _names.DescribeObligation(OutboundObligationKinds.DiscloseArtificialVoice);
        }

        if (voice.IdentifyCaller)
        {
            yield return _names.DescribeObligation(OutboundObligationKinds.IdentifyCaller);
        }

        if (voice.OfferOptOut)
        {
            yield return _names.DescribeObligation(OutboundObligationKinds.OptOutMechanism);
        }
    }

    private string DescribeRecording(RecordingParameters recording)
        => recording.ConsentOfAll
            ? S["Everybody in the call has to agree to the recording."]
            : recording.Disclose
                ? S["The call says that it is recorded."]
                : S["One person in the call has to agree to the recording."];

    private IEnumerable<string> DescribeRevocation(RevocationParameters revocation)
    {
        yield return S["The law gives {0} working days to honor a stop. Here it counts at once.", revocation.HonoredWithinBusinessDays];

        if (revocation.Channels.Length > 0)
        {
            yield return S["A stop reaches: {0}", string.Join(", ", revocation.Channels.Select(DescribeChannels))];
        }

        if (revocation.OneConfirmationAllowed)
        {
            yield return S["One text may confirm the stop."];
        }

        yield return revocation.KeptYears is int years ? S["The stop is kept for at least {0} years.", years] : S["The stop has no end."];
    }

    private IEnumerable<string> DescribeContent(MessageContentParameters content)
    {
        if (content.NameSender)
        {
            yield return _names.DescribeObligation(OutboundObligationKinds.NameSender);
        }

        if (content.OptOutLine)
        {
            yield return _names.DescribeObligation(OutboundObligationKinds.OptOutLine);
        }
    }

    private IEnumerable<string> DescribeCallerId(CallerIdParameters callerId)
    {
        yield return S["The number shown is one of the site's own."];

        if (callerId.CanBeCalledBack)
        {
            yield return S["Calling it back reaches the site."];
        }

        if (callerId.OriginalCallerAllowed)
        {
            yield return S["A forwarded call may show the number of the original caller."];
        }
    }

    private IEnumerable<string> DescribeReassigned(ReassignedNumberParameters reassigned)
    {
        yield return S["An answer of the database counts for {0} days.", reassigned.MaximumAnswerDays];
        yield return S["When the database knows nothing about the number: {0}", _names.DescribeOutcome(reassigned.WhenNoData)];
        yield return S["When the site has no account with the database: {0}", _names.DescribeOutcome(reassigned.WhenUnknown)];
    }

    private string DescribeWaiver(ConsentWaiver waiver)
    {
        var what = string.IsNullOrEmpty(waiver.Basis) ? DescribeKind(waiver.Kind) : DescribeBasis(waiver.Basis);

        return waiver.WithinMonths is int months ? S["{0}, for {1} months", what, months] : what;
    }

    private string DescribeKind(ConsentGrantKind kind)
        => kind switch
        {
            ConsentGrantKind.ExpressWritten => S["a consent in writing"],
            ConsentGrantKind.Express => S["a consent the person gave"],
            _ => S["any consent, also one that follows from what the person did"],
        };

    private string DescribeBasis(string basis)
        => basis switch
        {
            ConsentBases.Purchase => S["a purchase"],
            ConsentBases.Inquiry => S["a question or a request"],
            ConsentBases.Relationship => S["a contract, an account or a membership"],
            _ => basis,
        };

    private static string Time(TimeOnly time)
        => time.ToString("t", CultureInfo.CurrentCulture);

    private static string DescribeDays(IReadOnlyCollection<DayOfWeek> days)
    {
        var format = CultureInfo.CurrentCulture.DateTimeFormat;

        // The week starts where the reader's week starts.
        DayOfWeek[] ordered = [.. days.Distinct().OrderBy(day => ((int)day - (int)format.FirstDayOfWeek + 7) % 7)];
        var groups = new List<(DayOfWeek First, DayOfWeek Last)>();

        foreach (var day in ordered)
        {
            if (groups.Count > 0 && (int)day == ((int)groups[^1].Last + 1) % 7)
            {
                groups[^1] = (groups[^1].First, day);
            }
            else
            {
                groups.Add((day, day));
            }
        }

        return string.Join(", ", groups.Select(group => group.First == group.Last
            ? format.GetDayName(group.First)
            : $"{format.GetDayName(group.First)}–{format.GetDayName(group.Last)}"));
    }
}
