namespace CrestApps.OrchardCore.Tickets.Core.Services;

/// <summary>
/// The report of the copy of the ticket links into the shared record links: how many links of each kind the tickets
/// hold and how many of them were found among the record links. The tickets read the record links once it is verified.
/// </summary>
public sealed class TicketRecordLinksDocument : global::OrchardCore.Data.Documents.Document
{
    /// <summary>
    /// Gets or sets whether every ticket link was found among the record links.
    /// </summary>
    public bool Verified { get; set; }

    /// <summary>
    /// Gets or sets when the copy was verified, in UTC.
    /// </summary>
    public DateTime? VerifiedUtc { get; set; }

    /// <summary>
    /// Gets or sets how many links of each kind the tickets hold.
    /// </summary>
    public Dictionary<string, int> TicketLinks { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets how many of them were found among the record links, by kind.
    /// </summary>
    public Dictionary<string, int> RecordLinks { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
