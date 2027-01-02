namespace CrestApps.OrchardCore.Webhooks.Models;

/// <summary>
/// Represents an authenticated, normalized provider webhook delivery ready for durable acceptance.
/// </summary>
public sealed class ProviderWebhookInboxDelivery
{
    /// <summary>
    /// Gets or sets the canonical provider technical name.
    /// </summary>
    public string ProviderName { get; set; }

    /// <summary>
    /// Gets or sets the provider-scoped idempotency key for the delivery.
    /// </summary>
    public string DeliveryId { get; set; }

    /// <summary>
    /// Gets or sets the stable technical name of the inbox handler that owns the payload.
    /// </summary>
    public string HandlerName { get; set; }

    /// <summary>
    /// Gets or sets the normalized serialized payload.
    /// </summary>
    public string Payload { get; set; }

    /// <summary>
    /// Gets or sets the W3C <c>traceparent</c> of the request that delivered the payload, captured with
    /// <c>TraceContextPropagation.Capture()</c> when the payload was received, or <see langword="null"/> to have the
    /// inbox capture the trace current when the delivery is accepted. The dispatch that handles the delivery, inline or
    /// on the retry pass, links back to it.
    /// </summary>
    public string TraceParent { get; set; }

    /// <summary>
    /// Gets or sets when the provider says the delivered event happened, in UTC, or <see langword="null"/> when the
    /// provider sends no time the endpoint can trust (its signature covers it). With a time, the inbox refuses a delivery
    /// older than its freshness window, or further ahead than its clock skew, as
    /// <see cref="ProviderWebhookInboxAcceptanceStatus.Stale"/>: a captured delivery replayed after its idempotency
    /// tombstone is gone is never accepted again.
    /// </summary>
    public DateTime? OccurredUtc { get; set; }
}
