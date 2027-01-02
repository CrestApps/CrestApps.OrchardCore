namespace CrestApps.OrchardCore.Assets.Services;

/// <summary>
/// The result of a discovery upsert.
/// </summary>
/// <param name="Outcome">What it did.</param>
/// <param name="AssetId">The device's asset, when there is one.</param>
/// <param name="Errors">Why it was refused.</param>
public sealed record AssetDiscoveryResult(AssetDiscoveryOutcome Outcome, string AssetId, IReadOnlyList<string> Errors);
