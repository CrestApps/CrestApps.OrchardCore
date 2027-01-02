namespace CrestApps.OrchardCore.Assets.Services;

/// <summary>
/// An asset a failure reaches.
/// </summary>
/// <param name="AssetId">The impacted asset.</param>
/// <param name="Depth">How many relationships away it is, 1 for a direct one.</param>
/// <param name="Kind">The relationship it is reached through, read from the asset before it.</param>
/// <param name="ViaAssetId">The asset before it on the way.</param>
public sealed record AssetImpact(string AssetId, int Depth, string Kind, string ViaAssetId);
