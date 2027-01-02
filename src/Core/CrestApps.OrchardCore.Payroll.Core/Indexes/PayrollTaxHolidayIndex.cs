using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Indexes the legal holidays that move a tax deposit.
/// </summary>
public sealed class PayrollTaxHolidayIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the calendar.</summary>
    public string Calendar { get; set; }
}
