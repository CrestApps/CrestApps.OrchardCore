using CrestApps.OrchardCore.Payroll.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Maps the agencies payroll taxes are paid to to <see cref="PayrollTaxAgencyIndex"/> rows.
/// </summary>
public sealed class TaxAgencyIndexProvider : IndexProvider<TaxAgency>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TaxAgencyIndexProvider"/> class.
    /// </summary>
    public TaxAgencyIndexProvider()
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<TaxAgency> context)
    {
        context
            .For<PayrollTaxAgencyIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(entry => new PayrollTaxAgencyIndex
            {
                ItemId = entry.ItemId,
                Jurisdiction = entry.Jurisdiction,
            });
    }
}
