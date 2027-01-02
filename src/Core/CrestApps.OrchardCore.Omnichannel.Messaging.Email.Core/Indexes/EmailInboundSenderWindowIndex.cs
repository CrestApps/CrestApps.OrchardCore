using YesSql.Indexes;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Indexes;

/// <summary>
/// Indexes the arrival times one sender's emails to one address, which the sender throttle counts.
/// </summary>
public sealed class EmailInboundSenderWindowIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the record's identifier, made from the address and a hash of the sender.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets when the sender's newest email arrived.
    /// </summary>
    public DateTime LastReceivedUtc { get; set; }
}
