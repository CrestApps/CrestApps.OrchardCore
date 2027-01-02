using CrestApps.OrchardCore.Payroll.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Maps the occupations whose tips qualify to <see cref="PayrollTippedOccupationIndex"/> rows.
/// </summary>
public sealed class TippedOccupationIndexProvider : IndexProvider<TippedOccupation>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TippedOccupationIndexProvider"/> class.
    /// </summary>
    public TippedOccupationIndexProvider()
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<TippedOccupation> context)
    {
        context
            .For<PayrollTippedOccupationIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(entry => new PayrollTippedOccupationIndex
            {
                ItemId = entry.ItemId,
                Code = entry.Code,
            });
    }
}
