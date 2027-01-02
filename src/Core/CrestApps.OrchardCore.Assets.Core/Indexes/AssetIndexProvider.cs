using CrestApps.OrchardCore.Assets.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Assets.Core.Indexes;

/// <summary>
/// Maps assets.
/// </summary>
public sealed class AssetIndexProvider : IndexProvider<Asset>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AssetIndexProvider"/> class.
    /// </summary>
    public AssetIndexProvider()
    {
        CollectionName = AssetsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<Asset> context)
    {
        context.For<AssetIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(item => new AssetIndex
            {
                ItemId = item.ItemId,
                Number = item.Number,
                Name = item.Name,
                AssetTypeId = item.AssetTypeId,
                OwnerKind = item.OwnerKind.ToString(),
                OwnerId = item.OwnerId,
                ParentAssetId = item.ParentAssetId,
                Status = item.Status.ToString(),
                SerialNumber = item.SerialNumber,
                LifecycleState = item.LifecycleState?.ToString(),
                WarrantyEndDay = AssetDayNumbers.Of(item.Warranty?.EndDate),
            });
    }
}
