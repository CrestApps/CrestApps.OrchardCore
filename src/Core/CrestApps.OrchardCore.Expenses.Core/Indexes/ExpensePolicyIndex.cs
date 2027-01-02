using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Expenses.Core.Indexes;

/// <summary>
/// Indexes an expense policy by name and category.
/// </summary>
public sealed class ExpensePolicyIndex : CatalogItemIndex, INameAwareIndex
{
    public string Name { get; set; }

    public string CategoryId { get; set; }

    public bool Enabled { get; set; }
}
