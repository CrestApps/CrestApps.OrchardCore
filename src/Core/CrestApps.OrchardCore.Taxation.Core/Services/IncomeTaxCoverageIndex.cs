using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Indexes the taxes a site is expected to have rules for.
/// </summary>
public sealed class IncomeTaxCoverageIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the jurisdiction.</summary>
    public string Jurisdiction { get; set; }

    /// <summary>Gets or sets the tax's code.</summary>
    public string TaxCode { get; set; }
}
