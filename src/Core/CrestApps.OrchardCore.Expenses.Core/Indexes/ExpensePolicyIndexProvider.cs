using CrestApps.OrchardCore.Expenses.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Expenses.Core.Indexes;

/// <summary>
/// Maps <see cref="ExpensePolicy"/> to <see cref="ExpensePolicyIndex"/>.
/// </summary>
public sealed class ExpensePolicyIndexProvider : IndexProvider<ExpensePolicy>
{
    public ExpensePolicyIndexProvider()
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<ExpensePolicy> context)
        => context.For<ExpensePolicyIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(policy => new ExpensePolicyIndex
            {
                ItemId = policy.ItemId,
                Name = ExpenseIndexing.Cut(policy.Name, ExpenseIndexing.TextLength),
                CategoryId = ExpenseIndexing.Cut(policy.CategoryId, ExpenseIndexing.ForeignIdLength),
                Enabled = policy.Enabled,
            });
}
