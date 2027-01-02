using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.Models;

/// <summary>
/// The evidence that a person asked to be called back.
/// </summary>
public sealed record OutboundCallbackRequest
{
    /// <summary>
    /// Gets when they asked.
    /// </summary>
    public DateTime RequestedUtc { get; init; }

    /// <summary>
    /// Gets the number they asked to be called on.
    /// </summary>
    public PhoneNumber Number { get; init; }

    /// <summary>
    /// Gets where they asked, such as a queue's menu, a web form or a conversation.
    /// </summary>
    public string AskedIn { get; init; }

    /// <summary>
    /// Gets the id of the record the request is kept in.
    /// </summary>
    public string RecordId { get; init; }
}
