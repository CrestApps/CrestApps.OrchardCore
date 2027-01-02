namespace CrestApps.OrchardCore.Stripe.Services;

/// <summary>
/// The Stripe providers that use the test keys.
/// </summary>
/// <param name="Payments">Takes, verifies and refunds payments.</param>
/// <param name="RecurringPayments">Bills recurring agreements.</param>
public sealed record StripeTestProviders(StripeCheckoutPaymentProvider Payments, StripeRecurringPaymentProvider RecurringPayments);
