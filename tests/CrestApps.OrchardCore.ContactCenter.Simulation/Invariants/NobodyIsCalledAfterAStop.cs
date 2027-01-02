namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// Nobody who said that they don't want to be called is called after it was stored.
/// </summary>
public sealed class NobodyIsCalledAfterAStop : ICallInvariant
{
    /// <inheritdoc/>
    public string Id => "I13";

    /// <inheritdoc/>
    public IEnumerable<string> Check(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        foreach (var leg in view.NewLegs.Where(leg => leg.Kind == LegKind.Customer))
        {
            if (view.Stops.TryGetValue(leg.Party, out var stopped) && leg.CreatedUtc > stopped)
            {
                yield return $"{leg.Id} calls {leg.Party}, who asked {(leg.CreatedUtc - stopped).TotalSeconds:0.#} s before not to be called.";
            }
        }
    }
}
