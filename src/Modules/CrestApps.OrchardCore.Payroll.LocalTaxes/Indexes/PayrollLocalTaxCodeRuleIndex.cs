using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.Indexes;

/// <summary>
/// Indexes how each state's local tax codes are found.
/// </summary>
public sealed class PayrollLocalTaxCodeRuleIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the state.</summary>
    public string Jurisdiction { get; set; }
}
