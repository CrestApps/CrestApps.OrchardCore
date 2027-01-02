using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;

/// <summary>Indexes RMM connections.</summary>
public sealed class RmmConnectionIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the provider.</summary>
    public string Provider { get; set; }

    /// <summary>Gets or sets whether the connection is on.</summary>
    public bool Enabled { get; set; }
}
