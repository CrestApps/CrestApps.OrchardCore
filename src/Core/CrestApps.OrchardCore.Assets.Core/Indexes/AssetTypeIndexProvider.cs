using CrestApps.OrchardCore.Assets.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Assets.Core.Indexes;

/// <summary>
/// Maps asset types.
/// </summary>
public sealed class AssetTypeIndexProvider : IndexProvider<AssetType>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AssetTypeIndexProvider"/> class.
    /// </summary>
    public AssetTypeIndexProvider()
    {
        CollectionName = AssetsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<AssetType> context)
    {
        context.For<AssetTypeIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(item => new AssetTypeIndex { ItemId = item.ItemId, Name = item.Name, Category = item.Category.ToString() });
    }
}
