using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Expenses.Core.Indexes;

/// <summary>
/// Indexes an expense category by name.
/// </summary>
public sealed class ExpenseCategoryIndex : CatalogItemIndex, INameAwareIndex
{
    public string Name { get; set; }

    public bool Enabled { get; set; }
}
