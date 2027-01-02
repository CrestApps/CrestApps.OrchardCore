using CrestApps.OrchardCore.Assets.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Assets.Core.Indexes;

/// <summary>
/// Maps meter readings.
/// </summary>
public sealed class AssetMeterReadingIndexProvider : IndexProvider<AssetMeterReading>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="AssetMeterReadingIndexProvider"/> class.
    /// </summary>
    public AssetMeterReadingIndexProvider()
    {
        CollectionName = AssetsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<AssetMeterReading> context)
    {
        context.For<AssetMeterReadingIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(item => new AssetMeterReadingIndex { ItemId = item.ItemId, AssetId = item.AssetId, Meter = item.Meter, Utc = item.Utc });
    }
}
