using CrestApps.OrchardCore.Payroll.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Maps the pay a state counts differently to <see cref="PayrollPayCodeStateRuleIndex"/> rows.
/// </summary>
public sealed class PayCodeStateRuleIndexProvider : IndexProvider<PayCodeStateRule>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="PayCodeStateRuleIndexProvider"/> class.
    /// </summary>
    public PayCodeStateRuleIndexProvider()
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<PayCodeStateRule> context)
    {
        context
            .For<PayrollPayCodeStateRuleIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(entry => new PayrollPayCodeStateRuleIndex
            {
                ItemId = entry.ItemId,
                Jurisdiction = entry.Jurisdiction,
            });
    }
}
