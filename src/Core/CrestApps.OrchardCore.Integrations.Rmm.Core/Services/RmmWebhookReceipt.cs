namespace CrestApps.OrchardCore.Integrations.Rmm.Core.Services;

/// <summary>
/// The result of receiving a webhook.
/// </summary>
/// <param name="Status">What became of it.</param>
/// <param name="MessageId">The inbox message to dispatch once the answer is sent.</param>
public sealed record RmmWebhookReceipt(RmmWebhookReceiptStatus Status, string MessageId = null);
