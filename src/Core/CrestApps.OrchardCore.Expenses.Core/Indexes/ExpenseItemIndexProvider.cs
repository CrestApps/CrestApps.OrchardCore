using CrestApps.OrchardCore.Expenses.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Expenses.Core.Indexes;

/// <summary>
/// Maps each item of an <see cref="ExpenseReport"/> to an <see cref="ExpenseItemIndex"/> row.
/// </summary>
public sealed class ExpenseItemIndexProvider : IndexProvider<ExpenseReport>
{
    public ExpenseItemIndexProvider()
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ExpenseReport> context)
        => context.For<ExpenseItemIndex>()
            .ExclusiveToDocumentType()
            .Map(report => (report.Items ?? []).Select(item => new ExpenseItemIndex
            {
                ReportId = report.ItemId,
                ItemId = ExpenseIndexing.Cut(item.Id, ExpenseIndexing.IdLength),
                UserId = ExpenseIndexing.Cut(report.UserId, ExpenseIndexing.ForeignIdLength),
                Status = report.Status.ToString(),
                SubjectKind = item.Subject.IsEmpty ? null : ExpenseIndexing.Cut(item.Subject.Kind, ExpenseIndexing.ShortLength),
                SubjectId = item.Subject.IsEmpty ? null : ExpenseIndexing.Cut(item.Subject.Id, ExpenseIndexing.ForeignIdLength),
                AccountId = ExpenseIndexing.Cut(item.AccountId, ExpenseIndexing.ForeignIdLength),
                AgreementId = ExpenseIndexing.Cut(item.AgreementId, ExpenseIndexing.ForeignIdLength),
                ProjectId = ExpenseIndexing.Cut(item.ProjectId, ExpenseIndexing.ForeignIdLength),
                CategoryId = ExpenseIndexing.Cut(item.CategoryId, ExpenseIndexing.ForeignIdLength),
                PaymentMethod = item.PaymentMethod.ToString(),
                Billable = item.Billable,
                Billed = !string.IsNullOrEmpty(item.BillableItemId),
                Amount = item.Amount,
                Currency = item.Currency,
                ConvertedAmount = item.ConvertedAmount,
                Merchant = ExpenseIndexing.Cut(item.Merchant?.Trim().ToUpperInvariant(), ExpenseIndexing.TextLength),
                Date = item.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            }));
}
