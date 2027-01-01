using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Indexes;

/// <summary>
/// Maps how each state's local tax codes are found to <see cref="PayrollLocalTaxCodeRuleIndex"/> rows.
/// </summary>
public sealed class LocalTaxCodeRuleIndexProvider : IndexProvider<LocalTaxCodeRule>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="LocalTaxCodeRuleIndexProvider"/> class.
    /// </summary>
    public LocalTaxCodeRuleIndexProvider()
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<LocalTaxCodeRule> context)
    {
        context
            .For<PayrollLocalTaxCodeRuleIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(entry => new PayrollLocalTaxCodeRuleIndex
            {
                ItemId = entry.ItemId,
                Jurisdiction = entry.Jurisdiction,
            });
    }
}
