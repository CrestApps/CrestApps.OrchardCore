namespace CrestApps.OrchardCore.Assets.Models;

/// <summary>
/// A key another system knows an asset by.
/// </summary>
public sealed class AssetExternalKey
{
    /// <summary>
    /// Gets or sets the system, such as the name of a discovery source.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the asset's key in that system.
    /// </summary>
    public string Key { get; set; }
}
