using CrestApps.OrchardCore.Expenses.Models;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Expenses.Core.Indexes;

/// <summary>
/// Maps <see cref="MileageRate"/> to <see cref="MileageRateIndex"/>.
/// </summary>
public sealed class MileageRateIndexProvider : IndexProvider<MileageRate>
{
    public MileageRateIndexProvider()
    {
        CollectionName = ExpensesConstants.CollectionName;
    }

    /// <inheritdoc/>
    public override void Describe(DescribeContext<MileageRate> context)
        => context.For<MileageRateIndex>()
            .ExclusiveToDocumentType()
            .SingleRecordPerDocument()
            .Map(rate => new MileageRateIndex
            {
                ItemId = rate.ItemId,
                Name = ExpenseIndexing.Cut(rate.Name, ExpenseIndexing.TextLength),
                EffectiveFrom = rate.EffectiveFrom.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                Currency = rate.Currency,
            });
}
