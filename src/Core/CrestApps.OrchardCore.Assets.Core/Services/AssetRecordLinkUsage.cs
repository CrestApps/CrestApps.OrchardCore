using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.Localization;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Core.Services;

/// <summary>
/// Keeps an asset that other records link to from being deleted: another configuration item through a relationship, a
/// ticket it affects, a change that changes it or an agreement that covers it. The links would point at nothing, so the
/// asset is retired instead.
/// </summary>
public sealed class AssetRecordLinkUsage : IAssetUsage
{
    private readonly IRecordLinkStore _links;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AssetRecordLinkUsage"/> class.
    /// </summary>
    /// <param name="links">The record links store.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public AssetRecordLinkUsage(IRecordLinkStore links, IStringLocalizer<AssetRecordLinkUsage> stringLocalizer)
    {
        _links = links;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<string> GetUsageAsync(Asset asset, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(asset);

        if (string.IsNullOrEmpty(asset.ItemId))
        {
            return null;
        }

        var links = await _links.ListAsync(new RecordRef(AssetsConstants.RecordKind, asset.ItemId), cancellationToken);

        return links.Count switch
        {
            0 => null,
            1 => S["Another record is linked to it."],
            _ => S["{0} other records are linked to it.", links.Count],
        };
    }
}
