using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.PointOfSale.Services;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// A checkout nobody finished is closed with the provider its payer used, so every provider keeps a payment that took the
/// money when it is asked to cancel only an unpaid one.
/// </summary>
public sealed class VoidOnlyCancellationTests
{
    [Theory]
    [InlineData("the test provider", "paid-1", true, false)]
    [InlineData("the test provider", null, true, true)]
    [InlineData("the test provider", "paid-1", false, true)]
    [InlineData("the counter terminal", "paid-1", true, false)]
    [InlineData("the counter terminal", null, true, true)]
    [InlineData("the counter terminal", "paid-1", false, true)]
    public async Task CancelAsync_KeepsAPaymentThatTookTheMoney_WhenOnlyAnUnpaidOneMayBeCanceled(string name, string reference, bool voidOnly, bool cancels)
    {
        // Arrange
        ICheckoutPaymentProvider provider = name == "the test provider"
            ? new TestCheckoutPaymentProvider(new TestClock(new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc)), new PassThroughStringLocalizer<TestCheckoutPaymentProvider>())
            : new PosCounterCardPaymentProvider(new PassThroughStringLocalizer<PosCounterCardPaymentProvider>());

        // Act
        var result = await provider.CancelAsync(
            new CancelPaymentContext
            {
                Attempt = new PaymentAttempt { ItemId = "attempt-1", ProviderReference = reference, Currency = "USD", ExpectedAmount = 10m },
                VoidOnly = voidOnly,
            },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(cancels, result.Succeeded);
    }
}
