using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// When every call is over and everybody has finished, nothing is held: no lock, no offer, no leg, no call, no agent.
/// </summary>
public sealed class NothingIsLeftOver : ICallInvariant
{
    /// <inheritdoc/>
    public string Id => "I15";

    /// <inheritdoc/>
    public IEnumerable<string> Check(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        foreach (var key in view.HeldLocks)
        {
            yield return $"The lock {key} is held, and nothing runs.";
        }

        if (!view.HasEnded)
        {
            yield break;
        }

        foreach (var offer in view.Reservations.Where(offer => offer.Status == ReservationStatus.Pending))
        {
            yield return $"An offer to {offer.AgentId} is left.";
        }

        foreach (var leg in view.Legs.Where(leg => leg.IsLive))
        {
            yield return $"{leg.Id} ({leg.Kind}) is still up.";
        }

        foreach (var leg in view.Legs.Where(leg => leg.IsForgotten))
        {
            yield return $"{leg.Party} stayed on the silent line {leg.Id} until they hung up themselves.";
        }

        foreach (var session in view.Sessions)
        {
            yield return $"The application takes {session.ProviderCallId ?? "a call that was never placed"} to be {session.State}.";
        }

        foreach (var item in view.QueueItems.Where(item => item.Status != QueueItemStatus.Waiting))
        {
            yield return $"Work is left {item.Status} with {item.AgentId}.";
        }

        foreach (var agent in view.Agents.Where(agent => agent.PresenceStatus is AgentPresenceStatus.Reserved or AgentPresenceStatus.Busy or AgentPresenceStatus.WrapUp))
        {
            yield return $"{agent.ItemId} is left {agent.PresenceStatus}.";
        }
    }
}
