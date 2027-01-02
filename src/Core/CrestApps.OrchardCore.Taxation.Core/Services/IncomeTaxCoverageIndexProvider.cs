using CrestApps.OrchardCore.Taxation.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Maps the taxes a site is expected to have rules for to <see cref="IncomeTaxCoverageIndex"/> rows.
/// </summary>
public sealed class IncomeTaxCoverageIndexProvider : IndexProvider<IncomeTaxCoverage>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="IncomeTaxCoverageIndexProvider"/> class.
    /// </summary>
    public IncomeTaxCoverageIndexProvider()
    {
        CollectionName = TaxationConstants.IncomeTaxCollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<IncomeTaxCoverage> context)
    {
        context
            .For<IncomeTaxCoverageIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(tax => new IncomeTaxCoverageIndex
            {
                ItemId = tax.ItemId,
                Jurisdiction = tax.Jurisdiction,
                TaxCode = tax.TaxCode,
            });
    }
}
