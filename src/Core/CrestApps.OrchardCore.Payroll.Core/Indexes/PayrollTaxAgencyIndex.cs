using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Indexes the agencies payroll taxes are paid to.
/// </summary>
public sealed class PayrollTaxAgencyIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the jurisdiction.</summary>
    public string Jurisdiction { get; set; }
}
