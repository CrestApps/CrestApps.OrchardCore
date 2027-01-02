using CrestApps.Core.Data.YesSql.Indexes;

namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Indexes;

/// <summary>Indexes RMM alerts.</summary>
public sealed class RmmAlertIndex : CatalogItemIndex
{
    /// <summary>Gets or sets the connection.</summary>
    public string ConnectionId { get; set; }

    /// <summary>Gets or sets the alert key.</summary>
    public string AlertKey { get; set; }

    /// <summary>Gets or sets the status.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets the account.</summary>
    public string AccountId { get; set; }

    /// <summary>Gets or sets the ticket.</summary>
    public string TicketId { get; set; }

    /// <summary>Gets or sets the severity.</summary>
    public string Severity { get; set; }

    /// <summary>Gets or sets when it was raised.</summary>
    public DateTime RaisedUtc { get; set; }

    /// <summary>Gets or sets when it cleared.</summary>
    public DateTime? ClearedUtc { get; set; }

    /// <summary>Gets or sets the alert's title, which the alert list searches.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the device's name, which the alert list searches.</summary>
    public string DeviceName { get; set; }
}
