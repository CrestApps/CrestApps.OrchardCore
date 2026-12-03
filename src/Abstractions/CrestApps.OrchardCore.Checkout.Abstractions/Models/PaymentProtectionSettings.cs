namespace CrestApps.OrchardCore.Checkout.Models;

/// <summary>
/// Settings › Commerce › Checkout › Payment protection: what the store does when card payments are declined across the
/// store far more often than usual, the sign of card testers rotating networks.
/// </summary>
public sealed class PaymentProtectionSettings
{
    /// <summary>
    /// Gets or sets what happens while the store-wide decline limit is reached. Each choice records a payment issue.
    /// </summary>
    public DeclineSpikeAction OnDeclineSpike { get; set; } = DeclineSpikeAction.Notify;
}
