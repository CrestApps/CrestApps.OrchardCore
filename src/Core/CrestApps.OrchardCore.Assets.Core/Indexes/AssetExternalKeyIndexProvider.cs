using CrestApps.OrchardCore.Assets.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Assets.Core.Indexes;

/// <summary>
/// Maps each external key of an asset to an <see cref="AssetExternalKeyIndex"/> row.
/// </summary>
public sealed class AssetExternalKeyIndexProvider : IndexProvider<Asset>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AssetExternalKeyIndexProvider"/> class.
    /// </summary>
    public AssetExternalKeyIndexProvider()
    {
        CollectionName = AssetsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<Asset> context)
    {
        context.For<AssetExternalKeyIndex>()
            .ExclusiveToDocumentType()
            .Map(item => (item.ExternalKeys ?? [])
                .Where(key => !string.IsNullOrWhiteSpace(key?.Source) && !string.IsNullOrWhiteSpace(key.Key))
                .Select(key => new AssetExternalKeyIndex { ItemId = item.ItemId, Source = key.Source, Key = key.Key }));
    }
}
