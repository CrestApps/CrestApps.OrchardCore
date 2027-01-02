namespace CrestApps.OrchardCore.Assets.Models;

/// <summary>
/// The state of an asset.
/// </summary>
public enum AssetStatus
{
    /// <summary>
    /// In use.
    /// </summary>
    Active,

    /// <summary>
    /// Being serviced.
    /// </summary>
    InService,

    /// <summary>
    /// Out of service.
    /// </summary>
    OutOfService,

    /// <summary>
    /// No longer used.
    /// </summary>
    Retired,
}
