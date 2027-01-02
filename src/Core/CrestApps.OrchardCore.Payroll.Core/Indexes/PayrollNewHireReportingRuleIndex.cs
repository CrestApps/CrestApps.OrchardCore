using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Indexes the days to report a new hire.
/// </summary>
public sealed class PayrollNewHireReportingRuleIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the country or state.</summary>
    public string Jurisdiction { get; set; }
}
