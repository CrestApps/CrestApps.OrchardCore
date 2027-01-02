using CrestApps.OrchardCore.Assets.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Assets.Core.Indexes;

/// <summary>
/// Maps each asset a software license is installed on to a <see cref="SoftwareLicenseAssetIndex"/> row.
/// </summary>
public sealed class SoftwareLicenseAssetIndexProvider : IndexProvider<SoftwareLicense>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseAssetIndexProvider"/> class.
    /// </summary>
    public SoftwareLicenseAssetIndexProvider()
    {
        CollectionName = AssetsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<SoftwareLicense> context)
    {
        context.For<SoftwareLicenseAssetIndex>()
            .ExclusiveToDocumentType()
            .Map(item => (item.AssetIds ?? [])
                .Where(id => !string.IsNullOrEmpty(id))
                .Distinct(StringComparer.Ordinal)
                .Select(id => new SoftwareLicenseAssetIndex { ItemId = item.ItemId, AssetId = id }));
    }
}
