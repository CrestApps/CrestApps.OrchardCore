namespace CrestApps.OrchardCore.Checkout.Core.Models;

/// <summary>
/// How long a payment may stay without an outcome before a person is asked to look at it.
/// </summary>
public sealed class PaymentResolutionOptions
{
    /// <summary>
    /// Gets or sets how long a charge the provider never answered, or never confirmed, is checked before a payment issue is
    /// recorded for it. One day by default: gateways replay an idempotency key for about that long.
    /// </summary>
    public TimeSpan UnansweredAfter { get; set; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Gets or sets how long a payment may be settling before a payment issue is recorded for it. Ten days by default, more
    /// than a bank debit needs.
    /// </summary>
    public TimeSpan SettlingAfter { get; set; } = TimeSpan.FromDays(10);
}
