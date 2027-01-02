using CrestApps.OrchardCore.Telephony.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// One leg as the carrier knows it: what it did, and when. It is the truth the application is measured against.
/// </summary>
public sealed class SimulatedLeg
{
    /// <summary>
    /// Gets or sets the address the leg was sent to, when it isn't the party's number.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets what the application wrote on the leg, and reads again in every message about it.
    /// </summary>
    public string ClientState { get; set; }

    /// <summary>
    /// Gets or sets whether the leg is hung up when whoever it is joined to leaves.
    /// </summary>
    public bool EndsWithPeer { get; set; }

    /// <summary>
    /// Gets whether nothing was at the address the leg was sent to.
    /// </summary>
    public bool IsUnreachable { get; internal set; }

    /// <summary>
    /// Gets the id the application was given. It counts up, so a run is the same each time.
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Gets who is at the far end.
    /// </summary>
    public required LegKind Kind { get; init; }

    /// <summary>
    /// Gets the number or the agent's user id the leg goes to, or the number that called.
    /// </summary>
    public required string Party { get; init; }

    /// <summary>
    /// Gets the number shown to the far end, or the number that was called.
    /// </summary>
    public string OwnNumber { get; init; }

    /// <summary>
    /// Gets when the carrier took the request.
    /// </summary>
    public required DateTime CreatedUtc { get; init; }

    /// <summary>
    /// Gets what the person does, for a leg that reaches one.
    /// </summary>
    public CustomerPlan Plan { get; init; }

    /// <summary>
    /// Gets the decision of the outbound rules the leg was placed with, or <see langword="null"/> when it came without one.
    /// </summary>
    public string DecisionId { get; set; }

    /// <summary>
    /// Gets the activity the application said the leg is for.
    /// </summary>
    public string ActivityId { get; init; }

    /// <summary>
    /// Gets the offer an agent's leg was rung for ahead of time.
    /// </summary>
    public string ReservationId { get; init; }

    /// <summary>
    /// Gets a value indicating whether the application asked for a verdict on who answered.
    /// </summary>
    public bool DetectsMachines { get; init; }

    /// <summary>
    /// Gets a value indicating whether an agent's leg is joined to its peer as soon as it is answered.
    /// </summary>
    public bool JoinsOnAnswer { get; internal set; }

    /// <summary>
    /// Gets or sets the customer leg an agent's leg was rung for.
    /// </summary>
    public string PeerId { get; set; }

    /// <summary>
    /// Gets where the leg is.
    /// </summary>
    public LegState State { get; internal set; }

    /// <summary>
    /// Gets when it was answered.
    /// </summary>
    public DateTime? AnsweredUtc { get; internal set; }

    /// <summary>
    /// Gets when it ended.
    /// </summary>
    public DateTime? EndedUtc { get; internal set; }

    /// <summary>
    /// Gets why it ended.
    /// </summary>
    public HangupCause? Cause { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the far end ended it, rather than the application.
    /// </summary>
    public bool EndedByParty { get; internal set; }

    /// <summary>
    /// Gets the legs this one can hear, by id.
    /// </summary>
    public HashSet<string> JoinedTo { get; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets when it first was joined to another leg.
    /// </summary>
    public DateTime? FirstJoinedUtc { get; internal set; }

    /// <summary>
    /// Gets since when an answered leg hears nobody, or <see langword="null"/> while it is joined.
    /// </summary>
    public DateTime? AloneSinceUtc { get; internal set; }

    /// <summary>
    /// Gets what was played or said to the leg.
    /// </summary>
    public List<string> Heard { get; } = [];

    /// <summary>
    /// Gets a value indicating whether the leg is not over.
    /// </summary>
    public bool IsLive => State != LegState.Ended;

    /// <summary>
    /// Gets a value indicating whether the leg is with a person outside the site.
    /// </summary>
    public bool IsOutside => Kind != LegKind.Agent;

    /// <summary>
    /// Gets or sets a value indicating whether the application was never told of the call. For a call in, the message that
    /// it arrived was lost. For a call out, the answer to the request that placed it was lost: by the maintainer's decision
    /// such a call counts as not placed, the agent and the record are released at once, and the person may be called again,
    /// though their phone rings.
    /// </summary>
    public bool IsUnheard { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a request to hang up the leg was lost on its way.
    /// </summary>
    public bool IsReleaseLost { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether an agent hung up a line that had been silent for minutes, and that nobody had
    /// asked to hang up.
    /// </summary>
    public bool IsForgotten { get; set; }

    /// <summary>
    /// Gets or sets when the application was first told that the leg ended.
    /// </summary>
    public DateTime? EndToldUtc { get; set; }

    /// <summary>
    /// Gets the id of the interaction a transfer was marked with, so that the application is told how it went.
    /// </summary>
    public string InteractionId { get; internal set; }

    /// <summary>
    /// Gets what plays to the party now: music, a ringing tone or speech. Nothing means silence, or the other person.
    /// </summary>
    public string Audio { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether a request to play something was lost on its way.
    /// </summary>
    public bool IsAudioLost { get; internal set; }

    /// <summary>
    /// Gets or sets when an agent last sent the party on to somebody else.
    /// </summary>
    public DateTime? TransferredUtc { get; set; }

    /// <summary>
    /// Gets a value indicating whether the message that the party answered was lost.
    /// </summary>
    public bool IsAnswerLost { get; internal set; }

    /// <summary>
    /// Gets a value indicating whether the application could not know that the party answered: the message was lost, and the
    /// call was over before anything asks the carrier about a call that rings for long.
    /// </summary>
    public bool IsAnswerUnknown => IsAnswerLost && FirstJoinedUtc is null && EndedUtc - AnsweredUtc < TimeSpan.FromMinutes(1);
}
