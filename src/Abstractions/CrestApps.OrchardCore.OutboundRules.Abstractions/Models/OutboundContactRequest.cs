using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Models;

/// <summary>
/// One call or text somebody or something wants to make: what every path asks <see cref="Services.IOutboundRulesGate"/>
/// about.
/// </summary>
public sealed record OutboundContactRequest
{
    /// <summary>
    /// Gets the registered path the contact is made through, such as <c>telephony.soft-phone</c> (see
    /// <c>AddOutboundSource</c>). A path that isn't registered is refused.
    /// </summary>
    public string SourceKey { get; init; }

    /// <summary>
    /// Gets the channel: <see cref="ConsentChannels.Phone"/> or <see cref="ConsentChannels.Sms"/>. Empty takes the
    /// source's.
    /// </summary>
    public string Channel { get; init; }

    /// <summary>
    /// Gets why the contact is made, one of <see cref="ConsentPurposes"/>. Empty takes the source's default, and an
    /// unknown purpose is treated as <see cref="ConsentPurposes.Marketing"/>, the strictest.
    /// </summary>
    public string Purpose { get; init; }

    /// <summary>
    /// Gets how the contact is made and who speaks. <see cref="OutboundTechnology.None"/> takes the source's.
    /// </summary>
    public OutboundTechnology Technology { get; init; }

    /// <summary>
    /// Gets the number to reach.
    /// </summary>
    public PhoneNumber Destination { get; init; }

    /// <summary>
    /// Gets the number shown to the person, or the number a text is sent from; the default value when the carrier's
    /// default is used.
    /// </summary>
    public PhoneNumber CallerId { get; init; }

    /// <summary>
    /// Gets who the person is, or <see langword="null"/> for a bare number.
    /// </summary>
    public PartyRef? Party { get; init; }

    /// <summary>
    /// Gets the seller the contact is made for, when the site works for several; empty for the site itself.
    /// </summary>
    public string Seller { get; init; }

    /// <summary>
    /// Gets the campaign the attempt belongs to.
    /// </summary>
    public string CampaignId { get; init; }

    /// <summary>
    /// Gets the dialer profile the attempt belongs to.
    /// </summary>
    public string DialerProfileId { get; init; }

    /// <summary>
    /// Gets the conversation the contact continues.
    /// </summary>
    public string ConversationId { get; init; }

    /// <summary>
    /// Gets the kind of the record the contact is about, such as an activity.
    /// </summary>
    public string SubjectKind { get; init; }

    /// <summary>
    /// Gets the id of the record the contact is about.
    /// </summary>
    public string SubjectId { get; init; }

    /// <summary>
    /// Gets what the contact is about, for rules that count attempts "on the same subject"; the campaign or the
    /// subject's type. Empty counts every attempt.
    /// </summary>
    public string Topic { get; init; }

    /// <summary>
    /// Gets the user who makes the contact, or empty for the platform.
    /// </summary>
    public string ActorUserId { get; init; }

    /// <summary>
    /// Gets the business hours schedule the caller wants kept as well, such as the calendar of a cadence. It can only
    /// make the contact's hours narrower.
    /// </summary>
    public string HoursScheduleId { get; init; }

    /// <summary>
    /// Gets whether the hours of that schedule are read at the person's place instead of in the schedule's own time zone.
    /// </summary>
    public bool HoursScheduleAtPersonsPlace { get; init; }

    /// <summary>
    /// Gets the request for a callback the contact answers, which
    /// <see cref="ConsentPurposes.RequestedCallback"/> needs as evidence.
    /// </summary>
    public OutboundCallbackRequest CallbackRequest { get; init; }

    /// <summary>
    /// Gets the number of the caller whose call is forwarded, which a transferred leg may show.
    /// </summary>
    public PhoneNumber OriginalCallerId { get; init; }

    /// <summary>
    /// Gets a value indicating whether the call is recorded.
    /// </summary>
    public bool IsRecorded { get; init; }

    /// <summary>
    /// Gets who told the site which purpose the contact has, when it was set on a campaign or a template.
    /// </summary>
    public string PurposeClaimedBy { get; init; }

    /// <summary>
    /// Gets the stable business key of the attempt (the interaction, the message, the activity and its attempt number).
    /// The same key is the same attempt and has one stored decision. It is never made up per request.
    /// </summary>
    public string AttemptKey { get; init; }

    /// <summary>
    /// Gets the facts about the attempt that only its module knows, such as an activity's id for a campaign's own
    /// rules. They are stored with the decision, so nothing personal goes in.
    /// </summary>
    public IReadOnlyDictionary<string, string> Properties { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);
}
