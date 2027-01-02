using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Writing up a call ends, by the agent or by the application.
/// </summary>
public sealed class WrapUpEnds : ICallInvariant
{
    private static readonly TimeSpan _allowance = TimeSpan.FromSeconds(120);

    private readonly Since _since = new();

    /// <inheritdoc/>
    public string Id => "I4";

    /// <inheritdoc/>
    public IEnumerable<string> Check(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        // Counted from the start of this one, so two in a row are not taken for one.
        var writing = view.Agents
            .Where(agent => agent.PresenceStatus == AgentPresenceStatus.WrapUp)
            .Select(agent => $"{agent.ItemId} since {agent.PresenceChangedUtc:HH:mm:ss.fff}");

        return _since.GetOverdue(writing, view.NowUtc, view.MaximumWrapUp + _allowance)
            .Select(key => $"{key} is still writing up a call.");
    }
}
