using System.Globalization;
using CrestApps.OrchardCore.DncRegistry;
using CrestApps.OrchardCore.OutboundRules.Core.Facts;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Facts;
using Microsoft.Extensions.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Says in words what was known about a contact when it was decided.
/// </summary>
public sealed class OutboundFactTexts
{
    private readonly OutboundRuleNames _names;
    private readonly ILocalClock _localClock;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundFactTexts"/> class.
    /// </summary>
    /// <param name="names">The names of the parts of a rule.</param>
    /// <param name="localClock">The clock of the signed-in user.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundFactTexts(
        OutboundRuleNames names,
        ILocalClock localClock,
        IStringLocalizer<OutboundFactTexts> stringLocalizer)
    {
        _names = names;
        _localClock = localClock;
        S = stringLocalizer;
    }

    /// <summary>
    /// Describes the facts of a decision.
    /// </summary>
    /// <param name="facts">The facts.</param>
    public async Task<IReadOnlyList<OutboundFactText>> DescribeAsync(IEnumerable<OutboundFact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        var texts = new List<OutboundFactText>();

        foreach (var fact in facts)
        {
            // What the site set is on the settings page. It isn't about the person.
            if (fact.Key == OutboundFactKeys.SiteRules || GetLabel(fact.Key) is not { } label)
            {
                continue;
            }

            texts.Add(fact.State switch
            {
                OutboundFactState.Known => new OutboundFactText(fact.Key, label, await DescribeKnownAsync(fact), IsMissing: false),
                OutboundFactState.Unknown => new OutboundFactText(fact.Key, label, [S["Nothing is known."]], IsMissing: false),
                _ => new OutboundFactText(fact.Key, label, [S["It couldn't be read at that moment."]], IsMissing: true),
            });
        }

        return texts;
    }

    private string GetLabel(string key)
        => key switch
        {
            OutboundFactKeys.Location => S["Where the person can be"],
            OutboundFactKeys.Destination => S["Allowed numbers"],
            OutboundFactKeys.OptOut => S["Stops"],
            OutboundFactKeys.DoNotCall => S["Do-not-call lists"],
            OutboundFactKeys.ConsentGrants => S["Consents"],
            OutboundFactKeys.Attempts => S["Contacts before this one"],
            OutboundFactKeys.Abandonment => S["Abandoned calls of the campaign"],
            OutboundFactKeys.CampaignAttempts => S["Attempts of the campaign"],
            OutboundFactKeys.CallerId => S["Number shown"],
            OutboundFactKeys.SenderRegistration => S["Registration for texts"],
            OutboundFactKeys.ReassignedNumber => S["New owner of the number"],
            OutboundFactKeys.OwnHours => S["Your own hours"],
            _ => null,
        };

    private async Task<IReadOnlyList<string>> DescribeKnownAsync(OutboundFact fact)
        => fact.Key switch
        {
            OutboundFactKeys.Location => DescribeLocation(fact.As<LocationFact>()),
            OutboundFactKeys.Destination => [DescribeDestination(fact.As<DestinationFact>())],
            OutboundFactKeys.OptOut => DescribeStops(fact.As<OptOutFact>()),
            OutboundFactKeys.DoNotCall => await DescribeListsAsync(fact.As<DoNotCallFact>()),
            OutboundFactKeys.ConsentGrants => await DescribeGrantsAsync(fact.As<ConsentGrantsFact>()),
            OutboundFactKeys.Attempts => await DescribeAttemptsAsync(fact.As<AttemptsFact>()),
            OutboundFactKeys.Abandonment => [DescribeAbandonment(fact.As<AbandonmentFact>())],
            OutboundFactKeys.CampaignAttempts => await DescribeCampaignAsync(fact.As<CampaignAttemptsFact>()),
            OutboundFactKeys.CallerId => [DescribeCallerId(fact.As<CallerIdFact>())],
            OutboundFactKeys.SenderRegistration => [await DescribeRegistrationAsync(fact.As<SenderRegistrationFact>())],
            OutboundFactKeys.ReassignedNumber => [await DescribeReassignedAsync(fact.As<ReassignedNumberFact>())],
            _ => DescribeOwnHours(fact.As<OwnHoursFact>()),
        };

    private IReadOnlyList<string> DescribeLocation(LocationFact location)
        => location.Places.Length == 0
            ? [S["It isn't known."]]
            : [.. location.Places.Select(place =>
            {
                var name = string.IsNullOrEmpty(place.Jurisdiction) ? S["A place that isn't known"] : _names.DescribePlace(place.Jurisdiction);

                return place.Evidence switch
                {
                    PlaceEvidenceKinds.ContactAddress => S["{0}, by the address on the contact", name].Value,
                    PlaceEvidenceKinds.ContactTimeZone => S["{0}, by the time zone on the contact", name].Value,
                    PlaceEvidenceKinds.PersonSaid => S["{0}, as the person said", name].Value,
                    _ => S["{0}, by the number", name].Value,
                };
            }).Distinct(StringComparer.Ordinal)];

    private string DescribeDestination(DestinationFact destination)
        => destination.IsAllowed
            ? S["Your site allows calls to this number."]
            : string.IsNullOrEmpty(destination.Reason) ? S["Your site doesn't allow calls to this number."] : destination.Reason;

    private List<string> DescribeStops(OptOutFact stops)
    {
        var lines = new List<string>();

        if (stops.IsWaitingToBeRead)
        {
            lines.Add(S["A message that may be a stop waits to be read."]);
        }

        lines.AddRange(stops.Stops.Select(stop => string.IsNullOrEmpty(stop.Purpose)
            ? S["The person stopped: {0}", string.IsNullOrEmpty(stop.Channel) ? S["everything"] : _names.DescribeChannel(stop.Channel)].Value
            : S["The person stopped: {0}, {1}", _names.DescribeChannel(stop.Channel), _names.DescribePurpose(stop.Purpose)].Value));

        if (lines.Count == 0)
        {
            lines.Add(S["The person didn't stop anything."]);
        }

        return lines;
    }

    private async Task<IReadOnlyList<string>> DescribeListsAsync(DoNotCallFact lists)
    {
        if (lists.Lists.Length == 0)
        {
            return [S["No list was asked."]];
        }

        var lines = new List<string>();

        foreach (var list in lists.Lists)
        {
            var name = string.IsNullOrEmpty(list.Name) ? _names.DescribePlace(list.Country) : list.Name;
            var line = list.State switch
            {
                DoNotCallListState.Listed => S["{0}: the number is on it", name],
                DoNotCallListState.NotListed => S["{0}: the number isn't on it", name],
                DoNotCallListState.NotCovered => S["{0}: the copy doesn't cover the area code", name],
                DoNotCallListState.NotSetUp => S["{0}: not set up", name],
                _ => S["{0}: couldn't be read", name],
            };

            lines.Add(list.AsOfUtc is DateTime asOfUtc ? S["{0} (as of {1})", line, await ToLocalAsync(asOfUtc, "d")] : line);
        }

        return lines;
    }

    private async Task<IReadOnlyList<string>> DescribeGrantsAsync(ConsentGrantsFact grants)
    {
        if (grants.Grants.Length == 0)
        {
            return [S["No consent is on record."]];
        }

        var lines = new List<string>();

        foreach (var grant in grants.Grants.OrderByDescending(grant => grant.GivenUtc))
        {
            var what = $"{_names.DescribeChannel(grant.Channel)}: {string.Join(", ", grant.Purposes.Select(_names.DescribePurpose))}";
            var given = await ToLocalAsync(grant.GivenUtc, "d");

            lines.Add(grant.RevokedUtc is DateTime revokedUtc
                ? S["{0}, given {1}, withdrawn {2}", what, given, await ToLocalAsync(revokedUtc, "d")]
                : grant.EndsUtc is DateTime endsUtc
                    ? S["{0}, given {1}, ends {2}", what, given, await ToLocalAsync(endsUtc, "d")]
                    : S["{0}, given {1}", what, given]);
        }

        return lines;
    }

    private async Task<IReadOnlyList<string>> DescribeAttemptsAsync(AttemptsFact attempts)
    {
        var since = await ToLocalAsync(attempts.SinceUtc, "g");

        if (attempts.Attempts.Length == 0)
        {
            return [S["None since {0}", since]];
        }

        return
        [
            S["{0} since {1}", attempts.Attempts.Length, since],
            S["The last one: {0}", await ToLocalAsync(attempts.Attempts.Max(attempt => attempt.AtUtc), "g")],
        ];
    }

    private string DescribeAbandonment(AbandonmentFact abandonment)
    {
        var answered = abandonment.Days.Sum(day => day.Answered);
        var abandoned = abandonment.Days.Sum(day => day.Abandoned);

        if (answered == 0)
        {
            return S["No answered calls yet."];
        }

        return S["{0} of {1} answered calls reached nobody ({2}%).", abandoned, answered, (100d * abandoned / answered).ToString("0.##", CultureInfo.CurrentCulture)];
    }

    private async Task<IReadOnlyList<string>> DescribeCampaignAsync(CampaignAttemptsFact campaign)
    {
        var lines = new List<string>
        {
            campaign.Maximum is int maximum ? S["{0} of {1} made", campaign.Made, maximum] : S["{0} made", campaign.Made],
        };

        if (campaign.PauseEndsUtc is DateTime pauseEndsUtc)
        {
            lines.Add(S["The campaign waits until {0}.", await ToLocalAsync(pauseEndsUtc, "g")]);
        }

        if (campaign.IsNotInService)
        {
            lines.Add(S["The number isn't in service."]);
        }

        return lines;
    }

    private string DescribeCallerId(CallerIdFact callerId)
    {
        if (!callerId.IsGiven)
        {
            return S["No number is shown."];
        }

        return callerId.Ownership switch
        {
            CallerIdOwnership.Owned => S["It is one of your numbers."],
            CallerIdOwnership.Verified => S["It is on your list of verified numbers."],
            CallerIdOwnership.OriginalCaller => S["It is the number of the original caller."],
            _ => callerId.HasNumberList ? S["It is none of your numbers."] : S["Your site has no list of numbers to compare it with."],
        };
    }

    private async Task<string> DescribeRegistrationAsync(SenderRegistrationFact registration)
    {
        var state = registration.State switch
        {
            SenderRegistrationState.Registered => S["Registered"],
            SenderRegistrationState.Pending => S["Waiting for the carrier"],
            SenderRegistrationState.Rejected => S["Rejected by the carrier"],
            SenderRegistrationState.NotNeeded => S["Not needed"],
            _ => S["Not registered"],
        };

        return registration.IsLastKnown
            ? S["{0}, as the carrier last said on {1}", state, await ToLocalAsync(registration.AsOfUtc, "g")]
            : state;
    }

    private async Task<string> DescribeReassignedAsync(ReassignedNumberFact reassigned)
    {
        var answer = reassigned.Answer switch
        {
            ReassignedNumberAnswer.Yes => S["The number has a new owner since {0}.", reassigned.Since.ToString("d", CultureInfo.CurrentCulture)],
            ReassignedNumberAnswer.No => S["The number has the same owner since {0}.", reassigned.Since.ToString("d", CultureInfo.CurrentCulture)],
            _ => S["The database knows nothing about the number."],
        };

        return S["{0} Asked on {1}.", answer, await ToLocalAsync(reassigned.AskedUtc, "d")];
    }

    private IReadOnlyList<string> DescribeOwnHours(OwnHoursFact hours)
        => hours.Schedules.Length == 0
            ? [S["None are set."]]
            : [.. hours.Schedules.Select(schedule => schedule.AtPersonsPlace
                ? S["{0}, at the person's place", schedule.Name].Value
                : S["{0}, in the time zone of the schedule", schedule.Name].Value)];

    private async Task<string> ToLocalAsync(DateTime utc, string format)
        => (await _localClock.ConvertToLocalAsync(new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)))).ToString(format, CultureInfo.CurrentCulture);
}
