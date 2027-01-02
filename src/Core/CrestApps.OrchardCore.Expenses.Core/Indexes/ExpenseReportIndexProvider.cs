using CrestApps.OrchardCore.Expenses.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Expenses.Core.Indexes;

/// <summary>
/// Maps <see cref="ExpenseReport"/> to <see cref="ExpenseReportIndex"/>.
/// </summary>
public sealed class ExpenseReportIndexProvider : IndexProvider<ExpenseReport>
{
    public ExpenseReportIndexProvider()
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ExpenseReport> context)
        => context.For<ExpenseReportIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(report => new ExpenseReportIndex
            {
                ItemId = report.ItemId,
                Number = ExpenseIndexing.Cut(report.Number, ExpenseIndexing.ShortLength),
                UserId = ExpenseIndexing.Cut(report.UserId, ExpenseIndexing.ForeignIdLength),
                UserName = ExpenseIndexing.Cut(report.UserName, ExpenseIndexing.TextLength),
                StaffMemberId = ExpenseIndexing.Cut(report.StaffMemberId, ExpenseIndexing.ForeignIdLength),
                Status = report.Status.ToString(),
                Currency = report.Currency,
                Total = report.Total,
                HasPolicyExceptions = report.HasPolicyExceptions,
                SubmittedUtc = report.SubmittedUtc,
                DecidedUtc = report.DecidedUtc,
                CreatedUtc = report.CreatedUtc,
            });
}
