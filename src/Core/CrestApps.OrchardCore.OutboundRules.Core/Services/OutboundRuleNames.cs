using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Data;
using CrestApps.OrchardCore.OutboundRules.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using CrestApps.OrchardCore.PhoneNumbers;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.OutboundRules.Core.Services;

/// <summary>
/// Gives the parts of rules and decisions the names people read.
/// </summary>
public sealed class OutboundRuleNames
{
    private readonly IOutboundRuleSetProvider _ruleSets;
    private readonly ConsentPurposeNames _purposes;
    private readonly IPhoneNumberService _phoneNumbers;
    private readonly IStringLocalizerFactory _localizerFactory;
    private readonly OutboundSourceOptions _sources;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundRuleNames"/> class.
    /// </summary>
    /// <param name="ruleSets">The rules.</param>
    /// <param name="purposes">The names of the purposes.</param>
    /// <param name="phoneNumbers">The phone number service.</param>
    /// <param name="localizerFactory">The localizer factory.</param>
    /// <param name="sources">The registered sources.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public OutboundRuleNames(
        IOutboundRuleSetProvider ruleSets,
        ConsentPurposeNames purposes,
        IPhoneNumberService phoneNumbers,
        IStringLocalizerFactory localizerFactory,
        IOptions<OutboundSourceOptions> sources,
        IStringLocalizer<OutboundRuleNames> stringLocalizer)
    {
        _ruleSets = ruleSets;
        _purposes = purposes;
        _phoneNumbers = phoneNumbers;
        _localizerFactory = localizerFactory;
        _sources = sources.Value;
        S = stringLocalizer;
    }

    /// <summary>
    /// Gets the topics a rule can have, in the order people read them.
    /// </summary>
    public static IReadOnlyList<string> Families { get; } =
    [
        OutboundRuleFamilies.Coverage,
        OutboundRuleFamilies.Destination,
        OutboundRuleFamilies.OptOut,
        OutboundRuleFamilies.Registry,
        OutboundRuleFamilies.Hours,
        OutboundRuleFamilies.Consent,
        OutboundRuleFamilies.Revocation,
        OutboundRuleFamilies.Frequency,
        OutboundRuleFamilies.Campaign,
        OutboundRuleFamilies.Abandonment,
        OutboundRuleFamilies.Voice,
        OutboundRuleFamilies.Recording,
        OutboundRuleFamilies.MessageContent,
        OutboundRuleFamilies.CallerId,
        OutboundRuleFamilies.Registration,
        OutboundRuleFamilies.ReassignedNumber,
        OutboundRuleFamilies.RequestedCallback,
    ];

    /// <summary>
    /// Names what a rule is about.
    /// </summary>
    /// <param name="family">The family.</param>
    public string DescribeFamily(string family)
        => family switch
        {
            OutboundRuleFamilies.Coverage => S["Known and reviewed rules"],
            OutboundRuleFamilies.Destination => S["Allowed numbers"],
            OutboundRuleFamilies.OptOut => S["Stops"],
            OutboundRuleFamilies.Registry => S["Do-not-call lists"],
            OutboundRuleFamilies.Hours => S["Hours"],
            OutboundRuleFamilies.Consent => S["Consent"],
            OutboundRuleFamilies.Revocation => S["Honoring a stop"],
            OutboundRuleFamilies.Frequency => S["How often"],
            OutboundRuleFamilies.Campaign => S["Campaign attempts"],
            OutboundRuleFamilies.Abandonment => S["Abandoned calls"],
            OutboundRuleFamilies.Voice => S["Artificial voice"],
            OutboundRuleFamilies.Recording => S["Recording"],
            OutboundRuleFamilies.MessageContent => S["What a text says"],
            OutboundRuleFamilies.CallerId => S["Number shown"],
            OutboundRuleFamilies.Registration => S["Registration for texts"],
            OutboundRuleFamilies.ReassignedNumber => S["Numbers with a new owner"],
            OutboundRuleFamilies.RequestedCallback => S["Requested callbacks"],
            _ => family,
        };

    /// <summary>
    /// Names a place.
    /// </summary>
    /// <param name="code">The place's code, such as <c>US-FL</c>.</param>
    public string DescribePlace(string code)
        => string.IsNullOrEmpty(code) ? S["Your site"] : _ruleSets.GetRuleSet().GetJurisdiction(code)?.Name ?? code;

    /// <summary>
    /// Names a channel.
    /// </summary>
    /// <param name="channel">The channel.</param>
    public string DescribeChannel(string channel)
        => channel switch
        {
            ConsentChannels.Phone => S["Call"],
            ConsentChannels.Sms => S["Text"],
            _ => channel,
        };

    /// <summary>
    /// Names a purpose.
    /// </summary>
    /// <param name="purpose">The purpose.</param>
    public string DescribePurpose(string purpose)
        => _purposes.Describe(purpose);

    /// <summary>
    /// Names how a contact is made.
    /// </summary>
    /// <param name="technology">The technology.</param>
    public string DescribeTechnology(OutboundTechnology technology)
    {
        var parts = new List<string>();

        if (technology.HasFlag(OutboundTechnology.HumanDialed))
        {
            parts.Add(S["By a person"]);
        }

        if (technology.HasFlag(OutboundTechnology.AutomatedDialing))
        {
            parts.Add(S["Automated"]);
        }

        if (technology.HasFlag(OutboundTechnology.BulkMessage))
        {
            parts.Add(S["To many people at once"]);
        }

        if (technology.HasFlag(OutboundTechnology.AIConversation))
        {
            parts.Add(S["AI conversation"]);
        }

        if (technology.HasFlag(OutboundTechnology.ArtificialVoice))
        {
            parts.Add(S["Artificial voice"]);
        }

        if (technology.HasFlag(OutboundTechnology.PrerecordedVoice))
        {
            parts.Add(S["Recorded message"]);
        }

        return parts.Count == 0 ? S["Not known"] : string.Join(", ", parts);
    }

    /// <summary>
    /// Names the part of the platform that makes a contact.
    /// </summary>
    /// <param name="sourceKey">The source's key.</param>
    public string DescribeSource(string sourceKey)
        => !string.IsNullOrEmpty(sourceKey) && _sources.Sources.TryGetValue(sourceKey, out var source) && source.DisplayName is not null
            ? _localizerFactory.Localize(source.DisplayName).Value
            : sourceKey;

    /// <summary>
    /// Names an outcome.
    /// </summary>
    /// <param name="outcome">The outcome.</param>
    public string DescribeOutcome(OutboundOutcome outcome)
        => outcome switch
        {
            OutboundOutcome.Allowed => S["Allowed"],
            OutboundOutcome.NotBefore => S["Later"],
            _ => S["Refused"],
        };

    /// <summary>
    /// Names a review state.
    /// </summary>
    /// <param name="status">The state.</param>
    public string DescribeReview(OutboundReviewStatus status)
        => status switch
        {
            OutboundReviewStatus.Reviewed => S["Reviewed"],
            OutboundReviewStatus.Expired => S["Review is due"],
            _ => S["Not reviewed"],
        };

    /// <summary>
    /// Names what happened to an allowed contact.
    /// </summary>
    /// <param name="state">The state.</param>
    public string DescribeAttempt(OutboundAttemptState state)
        => state switch
        {
            OutboundAttemptState.Accepted => S["Handed to the carrier"],
            OutboundAttemptState.NotAccepted => S["The carrier didn't take it"],
            OutboundAttemptState.Unknown => S["The carrier gave no clear answer"],
            _ => S["Not made"],
        };

    /// <summary>
    /// Names something a contact has to do.
    /// </summary>
    /// <param name="kind">The kind of obligation.</param>
    /// <param name="value">Its value.</param>
    public string DescribeObligation(string kind, string value = null)
        => kind switch
        {
            OutboundObligationKinds.DiscloseArtificialVoice => S["Say that the voice is artificial"],
            OutboundObligationKinds.IdentifyCaller => S["Say who is calling"],
            OutboundObligationKinds.DiscloseRecording => S["Say that the call is recorded"],
            OutboundObligationKinds.RecordingConsentOfAll => S["Ask everybody in the call before recording"],
            OutboundObligationKinds.NameSender => S["Say who sends the text"],
            OutboundObligationKinds.OptOutLine => S["Say how to stop the texts"],
            OutboundObligationKinds.OptOutMechanism => S["Offer a way to stop further calls"],
            OutboundObligationKinds.AbandonedCallMessage => S["Play a message when no agent is free"],
            OutboundObligationKinds.MinimumRingSeconds => string.IsNullOrEmpty(value) ? S["Let it ring long enough"] : S["Let it ring for at least {0} seconds", value],
            _ => kind,
        };

    /// <summary>
    /// Formats a number the way people read it.
    /// </summary>
    /// <param name="number">The number.</param>
    public string DescribeNumber(PhoneNumber number)
        => number.HasValue ? _phoneNumbers.FormatForDisplay(number.Value) : S["No number"];
}
