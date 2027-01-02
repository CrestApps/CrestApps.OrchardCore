namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// Finds the changes that overlap a change: planned windows that cross and at least one configuration item both
/// affect. Changes on different items may run at the same time; the change calendar only warns, it never refuses.
/// </summary>
public static class ChangeOverlaps
{
    /// <summary>
    /// Finds the overlaps of a change among others.
    /// </summary>
    /// <param name="change">The change.</param>
    /// <param name="others">The other planned changes.</param>
    /// <returns>The overlaps, earliest first.</returns>
    public static IReadOnlyList<ChangeOverlap> Find(ChangeWindow change, IEnumerable<ChangeWindow> others)
    {
        ArgumentNullException.ThrowIfNull(change);

        if (change.EndUtc <= change.StartUtc || change.AssetIds is not { Count: > 0 })
        {
            return [];
        }

        var assets = change.AssetIds.ToHashSet(StringComparer.Ordinal);

        return [.. (others ?? [])
            .Where(other => other is not null
                && other.TicketId != change.TicketId
                && other.StartUtc < change.EndUtc
                && change.StartUtc < other.EndUtc)
            .Select(other => new ChangeOverlap(other, [.. (other.AssetIds ?? []).Where(assets.Contains).Distinct(StringComparer.Ordinal)]))
            .Where(overlap => overlap.SharedAssetIds.Count > 0)
            .OrderBy(overlap => overlap.Other.StartUtc)];
    }
}
