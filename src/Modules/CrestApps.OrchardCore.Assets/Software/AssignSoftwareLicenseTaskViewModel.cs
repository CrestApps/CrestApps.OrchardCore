using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets.Software;

/// <summary>
/// The settings of <see cref="AssignSoftwareLicenseTask"/>.
/// </summary>
public class AssignSoftwareLicenseTaskViewModel
{
    /// <summary>
    /// Gets or sets the license's id (Liquid).
    /// </summary>
    public string LicenseId { get; set; }

    /// <summary>
    /// Gets or sets the asset's id (Liquid).
    /// </summary>
    public string AssetId { get; set; }

    /// <summary>
    /// Gets or sets whether the license is removed from the asset instead.
    /// </summary>
    public bool Remove { get; set; }
}
