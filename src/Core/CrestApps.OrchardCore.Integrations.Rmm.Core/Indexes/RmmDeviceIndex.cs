using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;

/// <summary>Indexes RMM devices.</summary>
public sealed class RmmDeviceIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the connection.</summary>
    public string ConnectionId { get; set; }

    /// <summary>Gets or sets the device's id in the tool.</summary>
    public string ExternalId { get; set; }

    /// <summary>Gets or sets the account.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets whether the tool still lists the device.</summary>
    public bool Active { get; set; }

    /// <summary>Gets or sets when it was synced.</summary>
    public DateTime SyncedUtc { get; set; }
}
