using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.Models;

/// <summary>
/// A device an RMM tool reported, kept to count an account's devices and to report on what was synced.
/// </summary>
public sealed class RmmDevice : CatalogItem
{
    /// <summary>Gets or sets the connection.</summary>
    public string ConnectionId { get; set; }

    /// <summary>Gets or sets the device's id in the tool.</summary>
    public string ExternalId { get; set; }

    /// <summary>Gets or sets the organization's id in the tool.</summary>
    public string ExternalOrganizationId { get; set; }

    /// <summary>Gets or sets the mapped account, or <see langword="null"/>.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the device's name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the kind of device the tool gave (workstation, server...).</summary>
    public string DeviceClass { get; set; }

    /// <summary>Gets or sets the serial number.</summary>
    public string SerialNumber { get; set; }

    /// <summary>Gets or sets the manufacturer.</summary>
    public string Manufacturer { get; set; }

    /// <summary>Gets or sets the model.</summary>
    public string Model { get; set; }

    /// <summary>Gets or sets the operating system.</summary>
    public string OperatingSystem { get; set; }

    /// <summary>Gets or sets the asset the device became.</summary>
    public string AssetId { get; set; }

    /// <summary>Gets or sets when the device last reported to the tool.</summary>
    public DateTime? LastContactUtc { get; set; }

    /// <summary>Gets or sets when the device was last synced.</summary>
    public DateTime SyncedUtc { get; set; }

    /// <summary>Gets or sets whether the tool still lists the device.</summary>
    public bool Active { get; set; } = true;
}
