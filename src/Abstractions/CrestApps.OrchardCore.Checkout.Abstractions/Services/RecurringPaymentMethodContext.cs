namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// The agreement whose payment method <see cref="ICheckoutRecurringPaymentMethodProvider"/> changes.
/// </summary>
public sealed class RecurringPaymentMethodContext
{
    /// <summary>
    /// Gets or sets the provider's reference for the agreement.
    /// </summary>
    public string ProviderSubscriptionId { get; set; }

    /// <summary>
    /// Gets or sets what the agreement bills each cycle, tax included, in major currency units.
    /// </summary>
    public decimal Amount { get; set; }

    /// <summary>
    /// Gets or sets the ISO-4217 currency of <see cref="Amount"/>.
    /// </summary>
    public string Currency { get; set; }

    /// <summary>
    /// Gets or sets the UTC start of the cycle that could not be collected, or <see langword="null"/> when nothing is owed.
    /// </summary>
    public DateTime? UnpaidPeriodStartUtc { get; set; }

    /// <summary>
    /// Gets or sets the absolute address the provider's page returns the customer to. The provider may add values to it.
    /// </summary>
    public string ReturnUrl { get; set; }

    /// <summary>
    /// Gets or sets the absolute address the provider's page returns the customer to when they change their mind.
    /// </summary>
    public string CancelUrl { get; set; }

    /// <summary>
    /// Gets or sets the values of the return address. They come from the browser, so a provider checks them.
    /// </summary>
    public IReadOnlyDictionary<string, string> ProviderData { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
