using CrestApps.OrchardCore.Assets.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Assets.Core.Indexes;

/// <summary>
/// Maps software licenses.
/// </summary>
public sealed class SoftwareLicenseIndexProvider : IndexProvider<SoftwareLicense>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SoftwareLicenseIndexProvider"/> class.
    /// </summary>
    public SoftwareLicenseIndexProvider()
    {
        CollectionName = AssetsConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<SoftwareLicense> context)
    {
        context.For<SoftwareLicenseIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(item => new SoftwareLicenseIndex
            {
                ItemId = item.ItemId,
                Number = item.Number,
                Product = item.Product,
                AccountId = item.AccountId,
                ExpiresDay = AssetDayNumbers.Of(item.ExpiresOn),
            });
    }
}
