namespace CrestApps.OrchardCore.Integrations.Rmm.Services;

/// <summary>
/// An alert a webhook raises or clears.
/// </summary>
public sealed class RmmAlertEvent
{
    /// <summary>Gets or sets the key that names the alert in the tool: the same for its raise and its clear.</summary>
    public string AlertKey { get; set; }

    /// <summary>Gets or sets whether the webhook says the alert cleared.</summary>
    public bool Cleared { get; set; }

    /// <summary>Gets or sets the device's id in the tool.</summary>
    public string ExternalDeviceId { get; set; }

    /// <summary>Gets or sets the device's name.</summary>
    public string DeviceName { get; set; }

    /// <summary>Gets or sets the organization's id in the tool.</summary>
    public string ExternalOrganizationId { get; set; }

    /// <summary>Gets or sets the severity.</summary>
    public string Severity { get; set; }

    /// <summary>Gets or sets the title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the message.</summary>
    public string Message { get; set; }

    /// <summary>Gets or sets when it happened.</summary>
    public DateTime? OccurredUtc { get; set; }
}
