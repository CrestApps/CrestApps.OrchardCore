using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Taxation.Core.Services;

/// <summary>
/// Indexes the agreements between states.
/// </summary>
public sealed class IncomeTaxReciprocityIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the state the person lives in.</summary>
    public string Home { get; set; }

    /// <summary>Gets or sets the state the person works in.</summary>
    public string Work { get; set; }
}
