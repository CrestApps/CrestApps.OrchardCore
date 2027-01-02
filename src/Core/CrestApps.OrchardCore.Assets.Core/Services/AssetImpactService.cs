using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.Assets.Core.Services;

/// <summary>
/// The default <see cref="IAssetImpactService"/>: a breadth-first walk over the relationship links of the record links
/// store, one level at a time, never deeper than <see cref="AssetsConstants.MaxImpactDepth"/> and never past
/// <see cref="MaxAssets"/> assets.
/// </summary>
public sealed class AssetImpactService : IAssetImpactService
{
    /// <summary>
    /// The most assets one query lists.
    /// </summary>
    public const int MaxAssets = 500;

    private readonly IRecordLinkStore _links;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetImpactService"/> class.
    /// </summary>
    /// <param name="links">The record links store.</param>
    public AssetImpactService(IRecordLinkStore links)
    {
        _links = links;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<AssetImpact>> GetImpactAsync(string assetId, int maxDepth = AssetsConstants.MaxImpactDepth, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(assetId))
        {
            return [];
        }

        var depthLimit = Math.Clamp(maxDepth, 1, AssetsConstants.MaxImpactDepth);
        var impacts = new List<AssetImpact>();
        var seen = new HashSet<string>(StringComparer.Ordinal) { assetId };
        var level = new List<string> { assetId };

        for (var depth = 1; depth <= depthLimit && level.Count > 0; depth++)
        {
            var next = new List<string>();

            foreach (var current in level)
            {
                var record = new RecordRef(AssetsConstants.RecordKind, current);

                foreach (var link in await _links.ListAsync(record, cancellationToken))
                {
                    var outgoing = RecordLink.Same(link.From, record);
                    var other = outgoing ? link.To : link.From;
                    var kind = outgoing ? link.Kind : AssetLinkKinds.InverseOf(link.Kind);

                    if (!string.Equals(other.Kind, AssetsConstants.RecordKind, StringComparison.OrdinalIgnoreCase)
                        || !AssetLinkKinds.CarriesImpact(kind)
                        || !seen.Add(other.Id))
                    {
                        continue;
                    }

                    impacts.Add(new AssetImpact(other.Id, depth, kind, current));

                    if (impacts.Count >= MaxAssets)
                    {
                        return impacts;
                    }

                    next.Add(other.Id);
                }
            }

            level = next;
        }

        return impacts;
    }
}
