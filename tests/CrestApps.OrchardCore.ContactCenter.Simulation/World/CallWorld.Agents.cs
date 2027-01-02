using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

public sealed partial class CallWorld
{
    private readonly Dictionary<int, SimulatedAgent> _agents = [];

    /// <summary>
    /// Gets the agents.
    /// </summary>
    public IReadOnlyCollection<SimulatedAgent> Agents => _agents.Values;

    /// <summary>
    /// Gets the moment it is.
    /// </summary>
    internal DateTimeOffset Now => _site.Queue.Clock.GetUtcNow();

    internal void Schedule(TimeSpan delay, string name, Func<CancellationToken, Task> action)
        => _site.Queue.Schedule(delay, name, action);

    private SimulatedAgent GetAgent(int number)
        => _agents[number];

    private void AddAgent(AgentPlan plan)
    {
        var agent = new SimulatedAgent(this, plan);
        _agents.Add(plan.Number, agent);

        // Nobody starts at the same instant.
        Schedule(TimeSpan.FromMilliseconds(37 * plan.Number), $"{agent.Id} signs in", _ => agent.SignInAsync());
    }

    // What every screen shows after something happened.
    private void ShowScreens(WorldView view)
    {
        var offers = view.Reservations
            .Where(offer => offer.Status == ReservationStatus.Pending && NeedsClick(offer))
            .ToLookup(offer => offer.AgentId, StringComparer.Ordinal);

        foreach (var profile in view.Agents)
        {
            if (_agents.Values.FirstOrDefault(agent => agent.Id == profile.ItemId) is { } agent)
            {
                agent.Look(profile, offers[agent.Id], view.NowUtc);
            }
        }
    }

    // The dialer takes the offers of its own calls for the agent, unless the agent looks at the record first.
    private bool NeedsClick(ActivityReservation offer)
        => string.IsNullOrEmpty(offer.DialerProfileId) || _scenario.Settings.Mode == DialerMode.Preview;
}
