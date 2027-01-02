using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Expenses.Core.Indexes;

/// <summary>
/// Indexes a mileage rate by name and first day.
/// </summary>
public sealed class MileageRateIndex : CatalogItemIndex, INameAwareIndex
{
    public string Name { get; set; }

    public DateTime EffectiveFrom { get; set; }

    public string Currency { get; set; }
}
