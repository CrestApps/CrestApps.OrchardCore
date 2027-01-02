namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// What <see cref="ICheckoutRecurringPaymentMethodProvider"/> did with the payment method of an agreement.
/// </summary>
public sealed class RecurringPaymentMethodResult
{
    /// <summary>
    /// Gets or sets whether the step went as it should. A change can succeed while the payment tried with it is declined.
    /// </summary>
    public bool Succeeded { get; set; }

    /// <summary>
    /// Gets or sets the provider's page the customer continues on, or <see langword="null"/> when the change is finished.
    /// </summary>
    public string RedirectUrl { get; set; }

    /// <summary>
    /// Gets or sets the cycle the new payment method paid for, or <see langword="null"/> when nothing was collected.
    /// </summary>
    public RecurringCyclePayment Payment { get; set; }

    /// <summary>
    /// Gets or sets why the new payment method could not pay what is owed, in words for the customer; otherwise
    /// <see langword="null"/>.
    /// </summary>
    public string PaymentError { get; set; }

    /// <summary>
    /// Gets or sets the provider's page where the customer can pay what is owed in another way, such as by approving the
    /// payment with their bank; or <see langword="null"/>.
    /// </summary>
    public string PaymentUrl { get; set; }

    /// <summary>
    /// Gets or sets why the payment method was not changed, in words for the customer.
    /// </summary>
    public string ErrorMessage { get; set; }

    /// <summary>
    /// Creates a result that sends the customer to the provider's page.
    /// </summary>
    /// <param name="url">The page.</param>
    /// <returns>The result.</returns>
    public static RecurringPaymentMethodResult Redirect(string url)
        => new() { Succeeded = true, RedirectUrl = url };

    /// <summary>
    /// Creates a result that says that the payment method was changed.
    /// </summary>
    /// <param name="payment">The cycle it paid for; optional.</param>
    /// <param name="paymentError">Why it could not pay what is owed; optional.</param>
    /// <param name="paymentUrl">Where the customer can pay it in another way; optional.</param>
    /// <returns>The result.</returns>
    public static RecurringPaymentMethodResult Changed(RecurringCyclePayment payment = null, string paymentError = null, string paymentUrl = null)
        => new() { Succeeded = true, Payment = payment, PaymentError = paymentError, PaymentUrl = paymentUrl };

    /// <summary>
    /// Creates a result that says that the payment method was not changed.
    /// </summary>
    /// <param name="errorMessage">Why, in words for the customer.</param>
    /// <returns>The result.</returns>
    public static RecurringPaymentMethodResult Failure(string errorMessage)
        => new() { ErrorMessage = errorMessage };
}
