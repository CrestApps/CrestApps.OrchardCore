using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Integrations.Rmm.Models;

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
