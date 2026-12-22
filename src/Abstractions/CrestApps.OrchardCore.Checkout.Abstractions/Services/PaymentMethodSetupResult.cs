namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// What a <see cref="ICheckoutPaymentMethodSetupProvider"/> did: kept a payment method, sent the person to its page to
/// finish, or failed.
/// </summary>
public sealed class PaymentMethodSetupResult
{
    /// <summary>
    /// Gets the payment method the provider kept, or <see langword="null"/> when it has not kept one yet.
    /// </summary>
    public SavedPaymentMethod PaymentMethod { get; init; }

    /// <summary>
    /// Gets the address of the provider's page where the person finishes, or <see langword="null"/>.
    /// </summary>
    public string RedirectUrl { get; init; }

    /// <summary>
    /// Gets why no payment method was kept, to show to the person, or <see langword="null"/>.
    /// </summary>
    public string ErrorMessage { get; init; }

    /// <summary>
    /// Gets whether the provider kept a payment method.
    /// </summary>
    public bool Succeeded
        => PaymentMethod is not null && string.IsNullOrEmpty(ErrorMessage);

    /// <summary>
    /// Creates a result for a payment method the provider kept.
    /// </summary>
    /// <param name="paymentMethod">The payment method kept.</param>
    /// <returns>The result.</returns>
    public static PaymentMethodSetupResult Kept(SavedPaymentMethod paymentMethod)
    {
        ArgumentNullException.ThrowIfNull(paymentMethod);

        return new PaymentMethodSetupResult { PaymentMethod = paymentMethod };
    }

    /// <summary>
    /// Creates a result that sends the person to the provider's page to finish.
    /// </summary>
    /// <param name="redirectUrl">The address of the provider's page.</param>
    /// <returns>The result.</returns>
    public static PaymentMethodSetupResult Redirect(string redirectUrl)
    {
        ArgumentException.ThrowIfNullOrEmpty(redirectUrl);

        return new PaymentMethodSetupResult { RedirectUrl = redirectUrl };
    }

    /// <summary>
    /// Creates a result for a setup that kept nothing.
    /// </summary>
    /// <param name="errorMessage">Why, to show to the person.</param>
    /// <returns>The result.</returns>
    public static PaymentMethodSetupResult Failure(string errorMessage)
        => new() { ErrorMessage = errorMessage };
}
