namespace CrestApps.OrchardCore.Assets.Models;

/// <summary>
/// Where a configuration item is in its life.
/// </summary>
public enum AssetLifecycleState
{
    /// <summary>
    /// Bought, not yet received.
    /// </summary>
    Ordered,

    /// <summary>
    /// Received and waiting to be used.
    /// </summary>
    InStock,

    /// <summary>
    /// In use.
    /// </summary>
    Deployed,

    /// <summary>
    /// Away for repair.
    /// </summary>
    InRepair,

    /// <summary>
    /// No longer used, still owned.
    /// </summary>
    Retired,

    /// <summary>
    /// Sold, scrapped or given away.
    /// </summary>
    Disposed,
}
