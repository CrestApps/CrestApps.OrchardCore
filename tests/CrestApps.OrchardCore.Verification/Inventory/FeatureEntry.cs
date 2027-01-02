namespace CrestApps.OrchardCore.Verification.Inventory;

/// <summary>
/// A feature that a manifest declares.
/// </summary>
/// <param name="Id">The feature ID.</param>
/// <param name="Dependencies">The IDs of the features it turns on.</param>
internal sealed record FeatureEntry(string Id, IReadOnlyList<string> Dependencies);
