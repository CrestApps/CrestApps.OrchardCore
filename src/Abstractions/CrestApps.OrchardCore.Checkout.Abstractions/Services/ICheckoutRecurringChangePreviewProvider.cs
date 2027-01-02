namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// Implemented by a recurring payment provider that can say, before a change is made, exactly what it will charge for it.
/// </summary>
/// <remarks>
/// A customer agrees to an amount, so what they are shown has to be what the gateway invoices, to the cent. A gateway
/// rounds and prorates by its own rules, which is why the gateway is asked rather than imitated. The amount of a provider
/// without this is worked out by whoever owns the agreement.
/// </remarks>
public interface ICheckoutRecurringChangePreviewProvider
{
    /// <summary>
    /// Gets the key of the provider, the same as its <see cref="ICheckoutRecurringPaymentProvider.Key"/>.
    /// </summary>
    string Key { get; }

    /// <summary>
    /// Asks what a change would charge today. Nothing is changed.
    /// </summary>
    /// <param name="context">The change, with the moment it is prorated from.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The amounts, or a failure when the gateway could not tell.</returns>
    Task<RecurringChangePreview> PreviewUpdateAsync(UpdateRecurringPaymentContext context, CancellationToken cancellationToken = default);
}
