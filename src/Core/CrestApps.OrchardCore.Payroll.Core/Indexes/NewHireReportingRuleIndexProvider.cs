using CrestApps.OrchardCore.Payroll.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Maps the days to report a new hire to <see cref="PayrollNewHireReportingRuleIndex"/> rows.
/// </summary>
public sealed class NewHireReportingRuleIndexProvider : IndexProvider<NewHireReportingRule>
{
    /// <summary>
    /// Initializes a new instance of the <see cref="NewHireReportingRuleIndexProvider"/> class.
    /// </summary>
    public NewHireReportingRuleIndexProvider()
    {
        CollectionName = PayrollConstants.CollectionName;
    }

    /// <inheritdoc />
    public override void Describe(DescribeContext<NewHireReportingRule> context)
    {
        context
            .For<PayrollNewHireReportingRuleIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(entry => new PayrollNewHireReportingRuleIndex
            {
                ItemId = entry.ItemId,
                Jurisdiction = entry.Jurisdiction,
            });
    }
}
