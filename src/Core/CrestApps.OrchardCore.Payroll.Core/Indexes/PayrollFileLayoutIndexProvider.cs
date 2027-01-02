using CrestApps.OrchardCore.Payroll.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Maps the layouts of the agencies' files to <see cref="PayrollFileLayoutIndex"/> rows.
/// </summary>
public sealed class PayrollFileLayoutIndexProvider : IndexProvider<PayrollFileLayout>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PayrollFileLayoutIndexProvider"/> class.
    /// </summary>
    public PayrollFileLayoutIndexProvider()
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<PayrollFileLayout> context)
    {
        context
            .For<PayrollFileLayoutIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(entry => new PayrollFileLayoutIndex
            {
                ItemId = entry.ItemId,
                File = entry.File,
            });
    }
}
