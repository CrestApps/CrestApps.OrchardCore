using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// An agent is never on more calls than they may have, and a person is never called twice at once.
/// </summary>
public sealed class NobodyHasTwoCalls : ICallInvariant
{
    /// <inheritdoc/>
    public string Id => "I8";

    /// <inheritdoc/>
    public IEnumerable<string> Check(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        foreach (var agent in view.Agents)
        {
            var calls = view.Legs.Count(leg => leg.IsLive && leg.Kind == LegKind.Agent && leg.Party == agent.UserId && leg.JoinedTo.Count > 0);

            if (calls > Math.Max(1, agent.MaxConcurrentInteractions))
            {
                yield return $"{agent.ItemId} is on {calls} calls at once.";
            }
        }

        foreach (var person in view.Legs.Where(leg => leg is { IsLive: true, Kind: LegKind.Customer, IsUnheard: false }).GroupBy(leg => leg.Party).Where(group => group.Count() > 1))
        {
            yield return $"A person is called by {string.Join(" and ", person.Select(leg => leg.Id))} at once.";
        }
    }
}
