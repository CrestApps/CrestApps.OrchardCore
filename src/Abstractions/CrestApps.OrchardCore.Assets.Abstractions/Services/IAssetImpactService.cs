namespace CrestApps.OrchardCore.Assets.Services;

/// <summary>
/// Answers what a configuration item's failure would impact: the assets that depend on it, run on it, are installed on
/// it or sit inside it, and in turn the assets impacted by those, following the relationships to a bounded depth.
/// </summary>
public interface IAssetImpactService
{
    /// <summary>
    /// Lists the assets a failure of an asset impacts, nearest first. Each asset is listed once, at the depth it is first
    /// reached; the asset itself is never listed, even through a cycle.
    /// </summary>
    /// <param name="assetId">The failing asset.</param>
    /// <param name="maxDepth">How many relationships deep to follow, from 1 to <see cref="AssetsConstants.MaxImpactDepth"/>.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The impacted assets.</returns>
    Task<IReadOnlyList<AssetImpact>> GetImpactAsync(string assetId, int maxDepth = AssetsConstants.MaxImpactDepth, CancellationToken cancellationToken = default);
}
