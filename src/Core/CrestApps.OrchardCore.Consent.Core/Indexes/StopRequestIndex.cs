using CrestApps.OrchardCore.Consent.StopRequests;
using YesSql.Indexes;

namespace CrestApps.OrchardCore.Consent.Core.Indexes;

/// <summary>
/// Finds the messages that may be a request to stop.
/// </summary>
public sealed class StopRequestIndex : MapIndex
{
    /// <summary>
    /// Gets or sets the message's id.
    /// </summary>
    public string ItemId { get; set; }

    /// <summary>
    /// Gets or sets the person's address.
    /// </summary>
    public string Address { get; set; }

    /// <summary>
    /// Gets or sets what was decided.
    /// </summary>
    public StopRequestState State { get; set; }

    /// <summary>
    /// Gets or sets when they said it.
    /// </summary>
    public DateTime ReceivedUtc { get; set; }
}
