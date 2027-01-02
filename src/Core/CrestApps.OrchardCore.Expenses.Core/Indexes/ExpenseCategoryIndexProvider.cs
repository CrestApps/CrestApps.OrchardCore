using CrestApps.OrchardCore.Expenses.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Expenses.Core.Indexes;

/// <summary>
/// Maps <see cref="ExpenseCategory"/> to <see cref="ExpenseCategoryIndex"/>.
/// </summary>
public sealed class ExpenseCategoryIndexProvider : IndexProvider<ExpenseCategory>
{
    public ExpenseCategoryIndexProvider()
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ExpenseCategory> context)
        => context.For<ExpenseCategoryIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(category => new ExpenseCategoryIndex
            {
                ItemId = category.ItemId,
                Name = ExpenseIndexing.Cut(category.Name, ExpenseIndexing.TextLength),
                Enabled = category.Enabled,
            });
}
