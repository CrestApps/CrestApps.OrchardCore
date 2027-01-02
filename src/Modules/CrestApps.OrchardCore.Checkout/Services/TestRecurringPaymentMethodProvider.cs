using CrestApps.OrchardCore.Payments;
using Microsoft.Extensions.Localization;
using OrchardCore;

namespace CrestApps.OrchardCore.Checkout.Services;

/// <summary>
/// Changes the payment method of an agreement made with <see cref="TestCheckoutPaymentProvider"/>. It needs nothing from the
/// customer and pays a cycle that is owed at once, so a store can try what happens after a failed renewal. An amount that
/// ends in .02 is declined, as it is at the checkout.
/// </summary>
public sealed class TestRecurringPaymentMethodProvider : ICheckoutRecurringPaymentMethodProvider
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="TestRecurringPaymentMethodProvider"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The localizer for what the customer reads.</param>
    public TestRecurringPaymentMethodProvider(IStringLocalizer<TestRecurringPaymentMethodProvider> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public string Key => TestCheckoutPaymentProvider.ProviderKey;

    /// <inheritdoc/>
    public Task<RecurringPaymentMethodResult> BeginPaymentMethodChangeAsync(RecurringPaymentMethodContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.UnpaidPeriodStartUtc is not { } periodStart)
        {
            return Task.FromResult(RecurringPaymentMethodResult.Changed());
        }

        return Task.FromResult(Math.Abs(Money.ToMinorUnits(context.Amount, context.Currency)) % 100 == TestCheckoutPaymentProvider.DeclinedCents
            ? RecurringPaymentMethodResult.Changed(paymentError: S["The test payment was declined, because the amount ends in .02."])
            : RecurringPaymentMethodResult.Changed(new RecurringCyclePayment(periodStart, null, context.Amount, "test_pay_" + IdGenerator.GenerateId())));
    }

    /// <inheritdoc/>
    public Task<RecurringPaymentMethodResult> CompletePaymentMethodChangeAsync(RecurringPaymentMethodContext context, CancellationToken cancellationToken = default)
        => Task.FromResult(RecurringPaymentMethodResult.Failure(S["The test provider changes a payment method at once; there is nothing to finish."]));
}
