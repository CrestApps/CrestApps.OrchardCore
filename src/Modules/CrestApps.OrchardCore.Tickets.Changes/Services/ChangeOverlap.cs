namespace CrestApps.OrchardCore.Tickets.Changes.Services;

/// <summary>
/// Another change planned at the same time on the same configuration items.
/// </summary>
/// <param name="Other">The other change.</param>
/// <param name="SharedAssetIds">The assets both affect.</param>
public sealed record ChangeOverlap(ChangeWindow Other, IReadOnlyList<string> SharedAssetIds);
