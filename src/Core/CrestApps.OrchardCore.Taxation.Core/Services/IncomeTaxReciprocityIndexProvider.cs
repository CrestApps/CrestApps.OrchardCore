using CrestApps.OrchardCore.Taxation.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Maps agreements between states to <see cref="IncomeTaxReciprocityIndex"/> rows.
/// </summary>
public sealed class IncomeTaxReciprocityIndexProvider : IndexProvider<IncomeTaxReciprocity>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxReciprocityIndexProvider"/> class.
    /// </summary>
    public IncomeTaxReciprocityIndexProvider()
    {
        CollectionName = TaxationConstants.IncomeTaxCollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<IncomeTaxReciprocity> context)
    {
        context
            .For<IncomeTaxReciprocityIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(agreement => new IncomeTaxReciprocityIndex
            {
                ItemId = agreement.ItemId,
                Home = agreement.Home,
                Work = agreement.Work,
            });
    }
}
