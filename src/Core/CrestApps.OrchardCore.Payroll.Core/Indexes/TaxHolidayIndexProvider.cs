using CrestApps.OrchardCore.Payroll.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Maps the legal holidays that move a tax deposit to <see cref="PayrollTaxHolidayIndex"/> rows.
/// </summary>
public sealed class TaxHolidayIndexProvider : IndexProvider<TaxHoliday>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TaxHolidayIndexProvider"/> class.
    /// </summary>
    public TaxHolidayIndexProvider()
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<TaxHoliday> context)
    {
        context
            .For<PayrollTaxHolidayIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(entry => new PayrollTaxHolidayIndex
            {
                ItemId = entry.ItemId,
                Calendar = entry.Calendar,
            });
    }
}
