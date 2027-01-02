using CrestApps.OrchardCore.Telephony.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// What the carrier tells the application about a leg, as a webhook would.
/// </summary>
/// <param name="Id">The id of the message. A second delivery has the same.</param>
/// <param name="Leg">The leg.</param>
/// <param name="State">The state the leg went to.</param>
/// <param name="AtUtc">When it happened at the carrier.</param>
/// <param name="Cause">Why it ended.</param>
/// <param name="Verdict">Who answered, when the application asked for it.</param>
public sealed record CarrierNotice(
    string Id,
    SimulatedLeg Leg,
    LegState State,
    DateTime AtUtc,
    HangupCause? Cause = null,
    AnswerClassification? Verdict = null)
{
    /// <summary>
    /// Gets what happened in the carrier's own words, when it is something other than a new state.
    /// </summary>
    public string Event { get; init; }

    /// <summary>
    /// Gets what the message holds besides.
    /// </summary>
    public IReadOnlyDictionary<string, string> Details { get; init; }
}
