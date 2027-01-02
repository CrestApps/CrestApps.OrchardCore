using CrestApps.OrchardCore.Assets.Models;

namespace CrestApps.OrchardCore.Assets.Services;

/// <summary>
/// A device as a discovery source reports it. A value left <see langword="null"/> is not reported and leaves the
/// asset's value as it is.
/// </summary>
public sealed class DiscoveredAsset
{
    /// <summary>
    /// Gets or sets the device's key in the source, such as its device id.
    /// </summary>
    public string Key { get; set; }

    /// <summary>
    /// Gets or sets the asset type a new asset gets; required to create one.
    /// </summary>
    public string AssetTypeId { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the serial number.
    /// </summary>
    public string SerialNumber { get; set; }

    /// <summary>
    /// Gets or sets the manufacturer.
    /// </summary>
    public string Manufacturer { get; set; }

    /// <summary>
    /// Gets or sets the model.
    /// </summary>
    public string Model { get; set; }

    /// <summary>
    /// Gets or sets the kind of owner, with <see cref="OwnerId"/>.
    /// </summary>
    public AssetOwnerKind? OwnerKind { get; set; }

    /// <summary>
    /// Gets or sets the owner, such as the account the device was found at.
    /// </summary>
    public string OwnerId { get; set; }

    /// <summary>
    /// Gets or sets the state.
    /// </summary>
    public AssetStatus? Status { get; set; }

    /// <summary>
    /// Gets or sets the life cycle state.
    /// </summary>
    public AssetLifecycleState? LifecycleState { get; set; }

    /// <summary>
    /// Gets or sets values of the type's attributes, by name.
    /// </summary>
    public Dictionary<string, string> Attributes { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
