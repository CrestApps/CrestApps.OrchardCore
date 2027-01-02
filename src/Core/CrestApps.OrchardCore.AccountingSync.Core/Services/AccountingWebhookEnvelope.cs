namespace CrestApps.OrchardCore.AccountingSync.Core.Services;

/// <summary>
/// What the webhook endpoint puts in the provider inbox: the provider and the body it posted.
/// </summary>
public sealed class AccountingWebhookEnvelope
{
    /// <summary>
    /// Gets or sets the provider's technical name.
    /// </summary>
    public string Provider { get; set; }

    /// <summary>
    /// Gets or sets the body the provider posted.
    /// </summary>
    public string Body { get; set; }
}
