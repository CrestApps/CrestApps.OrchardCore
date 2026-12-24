namespace CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;

/// <summary>
/// Kept on an outbound message sent in bulk (for a broadcast, or by another outreach run such as a marketing campaign's),
/// so a message the channel held back (its sending address was at its limit, or the provider was briefly unreachable) is
/// counted on what it was sent for when the outbox sends it, or gives up on it.
/// </summary>
public sealed class MessagingBroadcastLink
{
    /// <summary>
    /// Gets or sets the identifier the message's outcome is counted under: the broadcast it was sent for, or, for a
    /// message another outreach run sent, that run.
    /// </summary>
    public string BroadcastId { get; set; }
}
