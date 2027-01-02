using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// A call at the carrier is known to the application, and a call the application takes to be going on is there at the carrier.
/// </summary>
public sealed class CallsMatchTheCarrier : ICallInvariant
{
    private static readonly TimeSpan _unknownCall = TimeSpan.FromSeconds(120);
    private static readonly TimeSpan _goneCall = TimeSpan.FromSeconds(420);

    private readonly Since _unknown = new();
    private readonly Since _gone = new();

    /// <inheritdoc/>
    public string Id => "I7";

    /// <inheritdoc/>
    public IEnumerable<string> Check(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        // A caller who waits is known by the interaction alone: the call gets its session when somebody takes it.
        var known = view.Sessions.Select(session => session.ProviderCallId)
            .Concat(view.Interactions.Where(item => !item.IsSettled).Select(item => item.ProviderInteractionId))
            .Where(id => id is not null).ToHashSet(StringComparer.Ordinal);
        var live = view.Legs.Where(leg => leg.IsLive && leg.IsOutside && !leg.IsUnheard).Select(leg => leg.Id).ToHashSet(StringComparer.Ordinal);

        foreach (var id in _unknown.GetOverdue(live.Except(known), view.NowUtc, _unknownCall))
        {
            yield return $"{id} is live at the carrier, and the application has no call for it.";
        }

        foreach (var id in _gone.GetOverdue(view.Sessions.Where(session => session.ProviderCallId is null || !live.Contains(session.ProviderCallId)).Select(session => session.ItemId), view.NowUtc, _goneCall))
        {
            var session = view.Sessions.First(item => item.ItemId == id);

            yield return $"The application takes {session.ProviderCallId ?? "a call that was never placed"} to be {session.State}, and the carrier has no such call.";
        }
    }
}
