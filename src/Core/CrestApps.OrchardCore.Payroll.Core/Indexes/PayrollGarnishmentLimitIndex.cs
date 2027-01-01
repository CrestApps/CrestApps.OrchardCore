using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Indexes the limits of garnishment orders.
/// </summary>
public sealed class PayrollGarnishmentLimitIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the kind of order.</summary>
    public string Type { get; set; }
}
