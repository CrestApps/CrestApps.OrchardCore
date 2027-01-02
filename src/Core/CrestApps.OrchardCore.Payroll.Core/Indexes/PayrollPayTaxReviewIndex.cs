using CrestApps.Core.Data.YesSql.Indexes;
using CrestApps.OrchardCore.Payroll.Models;
using YesSql.Indexes;
using YesSql.Sql;

namespace CrestApps.OrchardCore.Payroll.Core.Indexes;

/// <summary>
/// Finds the reviews of past pay by employer.
/// </summary>
public sealed class PayrollPayTaxReviewIndex : CatalogItemIndex
{
    /// <summary>
    /// Gets or sets the employer.
    /// </summary>
    public string EmployerId { get; set; }

    /// <summary>
    /// Gets or sets whether something is left to decide.
    /// </summary>
    public bool IsOpen { get; set; }
}
