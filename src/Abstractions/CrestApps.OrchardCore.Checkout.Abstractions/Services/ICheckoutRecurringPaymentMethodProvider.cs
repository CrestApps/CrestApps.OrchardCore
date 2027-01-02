namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// An optional capability of a payment provider: the customer of a recurring agreement gives it another payment method,
/// such as when their card expired, and a cycle that could not be collected is tried again with it.
/// </summary>
/// <remarks>
/// The card is typed on the provider's own page or in its own fields, so it never reaches this site. What comes back
/// through the browser is only trusted after the provider says it was begun for the same agreement.
/// </remarks>
public interface ICheckoutRecurringPaymentMethodProvider
{
    /// <summary>
    /// Gets the key of the provider this capability belongs to, which matches <see cref="ICheckoutPaymentProvider.Key"/>.
    /// </summary>
    string Key { get; }

    /// <summary>
    /// Starts changing the payment method. A provider with a page of its own answers with its address; one that needs
    /// nothing from the customer may have finished already.
    /// </summary>
    /// <param name="context">The agreement, and where the provider's page sends the customer.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>Where the customer goes, what was changed, or why it failed.</returns>
    Task<RecurringPaymentMethodResult> BeginPaymentMethodChangeAsync(RecurringPaymentMethodContext context, CancellationToken cancellationToken = default);

    /// <summary>
    /// Finishes the change after the customer came back from the provider's page. It can be asked more than once for the
    /// same change.
    /// </summary>
    /// <param name="context">The agreement, and the values the provider added to the return address.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>What was changed, or why it failed.</returns>
    Task<RecurringPaymentMethodResult> CompletePaymentMethodChangeAsync(RecurringPaymentMethodContext context, CancellationToken cancellationToken = default);
}
