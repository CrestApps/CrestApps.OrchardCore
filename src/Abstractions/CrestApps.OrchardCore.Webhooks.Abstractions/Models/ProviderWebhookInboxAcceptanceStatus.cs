namespace CrestApps.OrchardCore.Webhooks.Models;

/// <summary>
/// Identifies the result of accepting a provider webhook delivery into the durable inbox.
/// </summary>
public enum ProviderWebhookInboxAcceptanceStatus
{
    /// <summary>
    /// A new durable inbox message was committed.
    /// </summary>
    Accepted,

    /// <summary>
    /// The delivery was already committed and remains idempotently accepted.
    /// </summary>
    Duplicate,

    /// <summary>
    /// The delivery could not acquire its distributed acceptance lock.
    /// </summary>
    Busy,

    /// <summary>
    /// The delivery's event happened before the inbox's freshness window, or too far ahead of its clock, so it was
    /// refused and nothing was stored. The endpoint answers so the provider stops sending it.
    /// </summary>
    Stale,
}
