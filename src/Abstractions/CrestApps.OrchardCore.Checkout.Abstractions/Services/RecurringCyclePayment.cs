namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// A cycle of a recurring agreement that was paid.
/// </summary>
/// <param name="PeriodStartUtc">The UTC start of the cycle.</param>
/// <param name="PeriodEndUtc">The UTC end of the cycle, or <see langword="null"/> when the provider doesn't say.</param>
/// <param name="Amount">What was collected, tax included, in major currency units.</param>
/// <param name="TransactionId">The provider's reference for the payment.</param>
public sealed record RecurringCyclePayment(DateTime PeriodStartUtc, DateTime? PeriodEndUtc, decimal Amount, string TransactionId);
