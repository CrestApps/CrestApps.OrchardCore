namespace CrestApps.OrchardCore.Integrations.Rmm.Services;

/// <summary>
/// A device of an RMM tool.
/// </summary>
public sealed class RmmDeviceInfo
{
    /// <summary>Gets or sets the device's id in the tool.</summary>
    public string ExternalId { get; set; }

    /// <summary>Gets or sets the organization's id in the tool.</summary>
    public string ExternalOrganizationId { get; set; }

    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the kind of device.</summary>
    public string DeviceClass { get; set; }

    /// <summary>Gets or sets the serial number.</summary>
    public string SerialNumber { get; set; }

    /// <summary>Gets or sets the manufacturer.</summary>
    public string Manufacturer { get; set; }

    /// <summary>Gets or sets the model.</summary>
    public string Model { get; set; }

    /// <summary>Gets or sets the operating system.</summary>
    public string OperatingSystem { get; set; }

    /// <summary>Gets or sets when the device last reported.</summary>
    public DateTime? LastContactUtc { get; set; }
}
