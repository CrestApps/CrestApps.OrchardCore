namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// A change's planned window and the configuration items it affects, as the overlap check reads it.
/// </summary>
/// <param name="TicketId">The change's ticket.</param>
/// <param name="Number">The ticket number.</param>
/// <param name="StartUtc">When it is planned to start.</param>
/// <param name="EndUtc">When it is planned to end.</param>
/// <param name="AssetIds">The assets it affects.</param>
public sealed record ChangeWindow(string TicketId, string Number, DateTime StartUtc, DateTime EndUtc, IReadOnlyCollection<string> AssetIds);

/// <summary>
/// Another change planned at the same time on the same configuration items.
/// </summary>
/// <param name="Other">The other change.</param>
/// <param name="SharedAssetIds">The assets both affect.</param>
public sealed record ChangeOverlap(ChangeWindow Other, IReadOnlyList<string> SharedAssetIds);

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
