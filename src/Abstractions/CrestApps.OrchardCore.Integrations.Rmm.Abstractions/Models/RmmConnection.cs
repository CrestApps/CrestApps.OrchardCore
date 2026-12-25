using CrestApps.Core.Models;
using CrestApps.OrchardCore.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.Models;

/// <summary>
/// A connection to an RMM tool: which provider, the data connection that holds its address and credentials, where
/// alerts nobody mapped go, and whether a ticket is solved when its alert clears.
/// </summary>
public sealed class RmmConnection : CatalogItem, IAuditedModel
{
    /// <summary>Gets or sets the name.</summary>
    public string Name { get; set; }

    /// <summary>Gets or sets the provider (<see cref="Services.IRmmProvider.Name"/>).</summary>
    public string Provider { get; set; }

    /// <summary>
    /// Gets or sets the data connection (an HTTP API connection) with the tool's address, its credentials and the
    /// webhook key (secret <see cref="RmmConstants.WebhookSecretName"/>).
    /// </summary>
    public string DataConnectionId { get; set; }

    /// <summary>Gets or sets whether the connection syncs devices and accepts alerts.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Gets or sets the desk of alerts from mapped organizations, unless the mapping names one.</summary>
    public string DeskId { get; set; }

    /// <summary>Gets or sets the desk of alerts and devices nobody mapped to an account.</summary>
    public string TriageDeskId { get; set; }

    /// <summary>Gets or sets whether a ticket is solved when its alert clears.</summary>
    public bool AutoResolve { get; set; }

    /// <summary>Gets or sets the asset type of new devices.</summary>
    public string AssetTypeId { get; set; }

    /// <summary>Gets or sets when the devices were last synced.</summary>
    public DateTime? LastSyncUtc { get; set; }

    /// <summary>Gets or sets why the last sync failed, or <see langword="null"/>.</summary>
    public string LastSyncError { get; set; }

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }
}

/// <summary>
/// Maps an organization (client) of an RMM tool to an account, and optionally to a desk.
/// </summary>
public sealed class RmmAccountMapping : CatalogItem, IAuditedModel
{
    /// <summary>Gets or sets the connection.</summary>
    public string ConnectionId { get; set; }

    /// <summary>Gets or sets the organization's id in the tool.</summary>
    public string ExternalOrganizationId { get; set; }

    /// <summary>Gets or sets the organization's name in the tool.</summary>
    public string ExternalOrganizationName { get; set; }

    /// <summary>Gets or sets the account.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the desk of the organization's alerts, or <see langword="null"/> for the connection's.</summary>
    public string DeskId { get; set; }

    /// <inheritdoc/>
    public DateTime CreatedUtc { get; set; }

    /// <inheritdoc/>
    public DateTime? ModifiedUtc { get; set; }

    /// <inheritdoc/>
    public string OwnerId { get; set; }

    /// <inheritdoc/>
    public string Author { get; set; }
}

/// <summary>
/// Whether an alert is still raised.
/// </summary>
public enum RmmAlertStatus
{
    /// <summary>The alert is raised.</summary>
    Open,

    /// <summary>The tool reported that the alert cleared.</summary>
    Cleared,
}

/// <summary>
/// An alert of an RMM tool, kept once per alert key while it is open: a repeat counts as an occurrence, not a ticket.
/// </summary>
public sealed class RmmAlert : CatalogItem
{
    /// <summary>Gets or sets the connection.</summary>
    public string ConnectionId { get; set; }

    /// <summary>Gets or sets the key that names the alert in the tool (its condition series).</summary>
    public string AlertKey { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public RmmAlertStatus Status { get; set; }

    /// <summary>Gets or sets the device's id in the tool.</summary>
    public string ExternalDeviceId { get; set; }

    /// <summary>Gets or sets the device's name.</summary>
    public string DeviceName { get; set; }

    /// <summary>Gets or sets the organization's id in the tool.</summary>
    public string ExternalOrganizationId { get; set; }

    /// <summary>Gets or sets the mapped account, or <see langword="null"/> when nobody mapped the organization.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the severity the tool gave.</summary>
    public string Severity { get; set; }

    /// <summary>Gets or sets the title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the message.</summary>
    public string Message { get; set; }

    /// <summary>Gets or sets the ticket opened for the alert.</summary>
    public string TicketId { get; set; }

    /// <summary>Gets or sets how many times the tool raised it while it was open.</summary>
    public int Occurrences { get; set; } = 1;

    /// <summary>Gets or sets whether the ticket was solved when the alert cleared.</summary>
    public bool Resolved { get; set; }

    /// <summary>Gets or sets when the tool raised it.</summary>
    public DateTime RaisedUtc { get; set; }

    /// <summary>Gets or sets when the tool last reported it.</summary>
    public DateTime LastSeenUtc { get; set; }

    /// <summary>Gets or sets when it cleared.</summary>
    public DateTime? ClearedUtc { get; set; }
}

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
