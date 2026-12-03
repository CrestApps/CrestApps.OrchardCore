using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Models;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Stripe;

/// <summary>
/// Round 4: setting aside a payment the checkout no longer needs (an edit's release, a changed total, an expiry) went
/// through Stripe's plain cancel, which refunds a PaymentIntent that succeeded. A payment the buyer finished a moment
/// before was refunded. The cancel that never refunds cancels what Stripe hasn't taken, including one waiting for 3-D
/// Secure, and refuses for one that succeeded, is processing or holds an authorization.
/// </summary>
public sealed class StripeCheckoutCancelNeverRefundTests
{
    [Theory]
    [InlineData("requires_payment_method")]
    [InlineData("requires_confirmation")]
    [InlineData("requires_action")]
    public async Task APaymentStripeHasNotTaken_IsCanceled(string status)
    {
        var (provider, intents, refunds) = Create(status);

        var result = await provider.CancelAsync(NeverRefunding(), TestContext.Current.CancellationToken);

        Assert.True(result.Succeeded, result.ErrorMessage);
        intents.Verify(service => service.CancelAsync(It.IsAny<CancelPaymentIntentRequest>()), Times.Once);
        refunds.Verify(service => service.CreateAsync(It.IsAny<CreateRefundRequest>()), Times.Never);
    }

    [Theory]
    [InlineData("succeeded")]
    [InlineData("processing")]
    [InlineData("requires_capture")]
    public async Task APaymentStripeTookOrIsTaking_IsLeftAlone_AndNeverRefunded(string status)
    {
        var (provider, intents, refunds) = Create(status);

        var result = await provider.CancelAsync(NeverRefunding(), TestContext.Current.CancellationToken);

        Assert.False(result.Succeeded);
        intents.Verify(service => service.CancelAsync(It.IsAny<CancelPaymentIntentRequest>()), Times.Never);
        refunds.Verify(service => service.CreateAsync(It.IsAny<CreateRefundRequest>()), Times.Never);
    }

    private static CancelPaymentContext NeverRefunding()
        => new()
        {
            Attempt = new PaymentAttempt { ItemId = "attempt-1", ProviderReference = "pi_1", State = PaymentAttemptState.Pending, ExpectedAmount = 30m, Currency = "USD" },
            Reason = "The total changed before it was paid.",
            NeverRefund = true,
        };

    private static (StripeCheckoutPaymentProvider Provider, Mock<IStripePaymentIntentService> Intents, Mock<IStripeRefundService> Refunds) Create(string status)
    {
        var intents = new Mock<IStripePaymentIntentService>();
        intents.Setup(service => service.RetrieveAsync(It.IsAny<RetrievePaymentIntentRequest>()))
            .ReturnsAsync(new PaymentIntentDetails { Id = "pi_1", Status = status, Amount = 3000, AmountReceived = status == "succeeded" ? 3000 : 0, Currency = "usd" });
        intents.Setup(service => service.CancelAsync(It.IsAny<CancelPaymentIntentRequest>()))
            .ReturnsAsync(new PaymentIntentDetails { Id = "pi_1", Status = "canceled" });

        var refunds = new Mock<IStripeRefundService>();
        refunds.Setup(service => service.CreateAsync(It.IsAny<CreateRefundRequest>()))
            .ReturnsAsync(new RefundDetails { Id = "re_1", Status = "succeeded", Amount = 3000, Currency = "usd" });

        var provider = new StripeCheckoutPaymentProvider(
            intents.Object,
            Mock.Of<IStripePaymentMethodService>(),
            Mock.Of<IStripeSubscriptionService>(),
            refunds.Object,
            Mock.Of<IStripeCheckoutCustomerResolver>(),
            Mock.Of<IStripeWalletService>(),
            new InMemoryPaymentRefundStore(),
            new TestClock(DateTime.UtcNow),
            NullLogger<StripeCheckoutPaymentProvider>.Instance,
            new PassThroughStringLocalizer<StripeCheckoutPaymentProvider>());

        return (provider, intents, refunds);
    }
}
