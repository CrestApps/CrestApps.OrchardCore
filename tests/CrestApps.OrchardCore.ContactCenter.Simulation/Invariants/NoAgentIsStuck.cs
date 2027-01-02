using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// No agent is kept reserved or busy with nothing to do: no offer, no live leg, no call that goes on.
/// </summary>
public sealed class NoAgentIsStuck : ICallInvariant
{
    private static readonly TimeSpan _bound = TimeSpan.FromSeconds(180);

    private readonly Since _since = new();

    /// <inheritdoc/>
    public string Id => "I3";

    /// <inheritdoc/>
    public IEnumerable<string> Check(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        // Whether an accepted call reached the agent can't be found out while the carrier is down, so the agent is kept for it.
        // The time starts when the carrier is back.
        var stuck = !view.IsCarrierReachable ? [] : view.Agents
            .Where(agent => agent.PresenceStatus is AgentPresenceStatus.Reserved or AgentPresenceStatus.Busy)
            .Where(agent => !view.Legs.Any(leg => leg.IsLive && leg.Party == agent.UserId) &&
                !view.Reservations.Any(offer => offer.AgentId == agent.ItemId && offer.Status == ReservationStatus.Pending) &&
                !view.Legs.Any(leg => leg.IsLive && view.Sessions.Any(session => session.AgentId == agent.ItemId && session.ProviderCallId == leg.Id)))
            .Select(agent => agent.ItemId);

        return _since.GetOverdue(stuck, view.NowUtc, _bound)
            .Select(id => $"{id} has been {view.Agents.First(agent => agent.ItemId == id).PresenceStatus} for more than {_bound.TotalSeconds} s with nothing to do.");
    }
}
