using CrestApps.OrchardCore.Assets.Models;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// The Software Licenses card of an asset's page.
/// </summary>
public class AssetSoftwareLicensesViewModel
{
    /// <summary>
    /// Gets or sets the licenses installed on the asset.
    /// </summary>
    public IReadOnlyList<SoftwareLicense> Licenses { get; set; } = [];

    /// <summary>
    /// Gets or sets today, in the site's time zone.
    /// </summary>
    public DateOnly Today { get; set; }
}
