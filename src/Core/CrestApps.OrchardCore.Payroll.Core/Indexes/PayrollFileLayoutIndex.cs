using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Indexes the layouts of the agencies' files.
/// </summary>
public sealed class PayrollFileLayoutIndex : CatalogItemIndex
{
    /// <summary>Gets or sets whose file it is.</summary>
    public string File { get; set; }
}
