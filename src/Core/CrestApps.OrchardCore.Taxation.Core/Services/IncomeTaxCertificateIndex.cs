using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Indexes the withholding certificates.
/// </summary>
public sealed class IncomeTaxCertificateIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the jurisdictions, such as US-GA or US-*.</summary>
    public string Jurisdiction { get; set; }
}
