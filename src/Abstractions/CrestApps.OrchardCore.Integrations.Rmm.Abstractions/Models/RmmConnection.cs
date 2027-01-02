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
