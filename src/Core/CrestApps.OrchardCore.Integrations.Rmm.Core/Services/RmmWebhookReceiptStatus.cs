namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

/// <summary>
/// What became of a webhook an RMM tool sent.
/// </summary>
public enum RmmWebhookReceiptStatus
{
    /// <summary>The webhook was stored in the provider webhook inbox.</summary>
    Accepted,

    /// <summary>The same delivery was stored before.</summary>
    Duplicate,

    /// <summary>No connection that is on has the id.</summary>
    NotFound,

    /// <summary>The signature or key is missing or wrong.</summary>
    Unauthorized,

    /// <summary>The inbox could not store it; the tool should send it again.</summary>
    Unavailable,

    /// <summary>The alert happened outside the inbox's freshness window, so the webhook was refused as a replay.</summary>
    Stale,
}
