using CrestApps.OrchardCore.Payroll.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Maps the limits of garnishment orders to <see cref="PayrollGarnishmentLimitIndex"/> rows.
/// </summary>
public sealed class GarnishmentLimitIndexProvider : IndexProvider<GarnishmentLimit>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="GarnishmentLimitIndexProvider"/> class.
    /// </summary>
    public GarnishmentLimitIndexProvider()
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<GarnishmentLimit> context)
    {
        context
            .For<PayrollGarnishmentLimitIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(entry => new PayrollGarnishmentLimitIndex
            {
                ItemId = entry.ItemId,
                Type = entry.Type.ToString(),
            });
    }
}
