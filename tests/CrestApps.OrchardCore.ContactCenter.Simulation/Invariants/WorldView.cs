using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.OutboundRules.Reference;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// The application and the carrier at one moment, side by side. What must hold in a run is checked against it.
/// </summary>
public sealed record WorldView
{
    /// <summary>
    /// Gets a value indicating whether the dialer calls ahead of the agents, which is what abandoned calls are counted for.
    /// </summary>
    public bool IsPaced { get; init; } = true;

    /// <summary>
    /// Gets the moment.
    /// </summary>
    public required DateTime NowUtc { get; init; }

    /// <summary>
    /// Gets the longest an agent may write up a call before the application ends it.
    /// </summary>
    public TimeSpan MaximumWrapUp { get; init; } = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Gets a value indicating whether a call is expected to say who answered before an agent is joined.
    /// </summary>
    public bool DetectsMachines { get; init; }

    /// <summary>
    /// Gets the agents who are signed in.
    /// </summary>
    public IReadOnlyList<AgentProfile> Agents { get; init; } = [];

    /// <summary>
    /// Gets the offers that are open or taken.
    /// </summary>
    public IReadOnlyList<ActivityReservation> Reservations { get; init; } = [];

    /// <summary>
    /// Gets the work that waits or is with an agent.
    /// </summary>
    public IReadOnlyList<QueueItem> QueueItems { get; init; } = [];

    /// <summary>
    /// Gets the calls the application takes to be going on.
    /// </summary>
    public IReadOnlyList<CallSession> Sessions { get; init; } = [];

    /// <summary>
    /// Gets the interactions that are not over, or, when the run has ended, all of them.
    /// </summary>
    public IReadOnlyList<Interaction> Interactions { get; init; } = [];

    /// <summary>
    /// Gets the records of the campaign. Only read when the run has ended.
    /// </summary>
    public IReadOnlyList<OmnichannelActivity> Activities { get; init; } = [];

    /// <summary>
    /// Gets the decisions of the outbound rules about the legs that are new.
    /// </summary>
    public IReadOnlyList<OutboundDecisionRecord> Decisions { get; init; } = [];

    /// <summary>
    /// Gets the numbers of the people who said that they don't want to be called, with the moment it was stored.
    /// </summary>
    public IReadOnlyDictionary<string, DateTime> Stops { get; init; } = new Dictionary<string, DateTime>();

    /// <summary>
    /// Gets what people agreed to, by their number.
    /// </summary>
    public IReadOnlyDictionary<string, Agreement> Agreements { get; init; } = new Dictionary<string, Agreement>();

    /// <summary>
    /// Gets a value indicating whether the campaign sells something.
    /// </summary>
    public bool Sells { get; init; }

    /// <summary>
    /// Gets the largest share of answered calls nobody may be there for, in percent. Zero when the campaign has no such limit.
    /// </summary>
    public double MaximumAbandonedPercent { get; init; }

    /// <summary>
    /// Gets the legs that are new.
    /// </summary>
    public IReadOnlyList<SimulatedLeg> NewLegs { get; init; } = [];

    /// <summary>
    /// Gets every leg of the carrier.
    /// </summary>
    public IReadOnlyList<SimulatedLeg> Legs { get; init; } = [];

    /// <summary>
    /// Gets the locks that are held between two events.
    /// </summary>
    public IReadOnlyCollection<string> HeldLocks { get; init; } = [];

    /// <summary>
    /// Gets a value indicating whether the carrier can be asked and told something.
    /// </summary>
    public bool IsCarrierReachable { get; init; } = true;

    /// <summary>
    /// Gets a value indicating whether everything has come to rest: nobody is on the phone, and everybody had time to finish.
    /// </summary>
    public bool HasEnded { get; init; }
}
