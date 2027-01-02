using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Indexes the pay a state counts differently.
/// </summary>
public sealed class PayrollPayCodeStateRuleIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the state.</summary>
    public string Jurisdiction { get; set; }
}
