using YesSql.Indexes;

namespace CrestApps.OrchardCore.DncRegistry.RegistryFiles.Indexes;

/// <summary>
/// Finds the site's copy of a registry by its country.
/// </summary>
public sealed class RegistryCopyIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the country.
    /// </summary>
    public string Country { get; set; }
}
