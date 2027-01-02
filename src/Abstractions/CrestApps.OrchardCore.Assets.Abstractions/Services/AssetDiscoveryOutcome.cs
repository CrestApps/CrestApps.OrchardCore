namespace CrestApps.OrchardCore.Assets.Services;

/// <summary>
/// What a discovery upsert did.
/// </summary>
public enum AssetDiscoveryOutcome
{
    /// <summary>
    /// A new asset was created for the device.
    /// </summary>
    Created,

    /// <summary>
    /// The device's asset was changed.
    /// </summary>
    Updated,

    /// <summary>
    /// The device's asset already had every reported value, or kept them by hand.
    /// </summary>
    Unchanged,

    /// <summary>
    /// The device was refused, such as a new device without an asset type.
    /// </summary>
    Refused,
}
