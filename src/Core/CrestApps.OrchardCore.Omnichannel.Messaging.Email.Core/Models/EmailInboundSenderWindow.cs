using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

/// <summary>
/// When one sender's recent emails to one address arrived, which the sender throttle counts. Only the times inside the
/// address's window are kept. The item identifier is made from the address and a hash of the sender, so the record
/// never stores the sender's address itself.
/// </summary>
public sealed class EmailInboundSenderWindow : CatalogItem
{
    /// <summary>
    /// Gets or sets the identifier of the business's address.
    /// </summary>
    public string AddressId { get; set; }

    /// <summary>
    /// Gets or sets when the sender's recent emails arrived, oldest first.
    /// </summary>
    public List<DateTime> ReceivedUtc { get; set; } = [];

    /// <summary>
    /// Gets or sets when the newest of them arrived, which tells the pruning task the record is no longer needed.
    /// </summary>
    public DateTime LastReceivedUtc { get; set; }
}
