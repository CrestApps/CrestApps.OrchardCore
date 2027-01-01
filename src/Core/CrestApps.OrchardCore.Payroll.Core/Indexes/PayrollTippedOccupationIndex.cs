using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Indexes the occupations whose tips qualify.
/// </summary>
public sealed class PayrollTippedOccupationIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the code.</summary>
    public string Code { get; set; }
}
