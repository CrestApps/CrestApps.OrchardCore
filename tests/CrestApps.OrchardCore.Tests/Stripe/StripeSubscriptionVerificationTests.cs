using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Models;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using CrestApps.OrchardCore.Transactions.Models;

namespace CrestApps.OrchardCore.Tests.Stripe;

/// <summary>
/// A recurring obligation is settled by a Stripe subscription rather than a single charge, so verification
/// has to read the subscription back. These tests pin the one thing that must never go wrong: an agreement
/// is only treated as paid when Stripe says its first invoice actually collected.
/// </summary>
public sealed class StripeSubscriptionVerificationTests
{
    [Fact]
    public async Task VerifyAsync_WhenTheFirstInvoiceIsPaid_Succeeds()
    {
        // Arrange
        var provider = CreateProvider(new SubscriptionDetails
        {
            Id = "sub_1",
            Status = "active",
            Currency = "USD",
            LatestInvoicePaid = true,
            AmountPaid = 22m,
            LatestPaymentId = "pi_1",
            LiveMode = true,
        });

        // Act
        var result = await provider.VerifyAsync(new VerifyPaymentContext { Attempt = CreateAttempt() }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PaymentStatus.Succeeded, result.Status);
        Assert.True(result.ReportsAuthoritativeAmount);
        Assert.Equal("pi_1", result.TransactionId);

        // The tax is the immutable amount the checkout captured, so the net is the gross Stripe collected
        // minus that tax.
        Assert.Equal(20m, result.Amount);
        Assert.Equal(2m, result.TaxAmount);
        Assert.Equal(GatewayMode.Live, result.GatewayMode);
    }

    /// <summary>
    /// A trial establishes a real agreement with nothing collected yet. Leaving it outstanding would stall a
    /// checkout the customer completed correctly.
    /// </summary>
    [Fact]
    public async Task VerifyAsync_ForATrial_SucceedsWithNothingCollected()
    {
        // Arrange
        var provider = CreateProvider(new SubscriptionDetails
        {
            Id = "sub_1",
            Status = "trialing",
            Currency = "USD",
            LatestInvoicePaid = false,
            AmountPaid = 0m,
        });

        // Act
        var result = await provider.VerifyAsync(new VerifyPaymentContext { Attempt = CreateAttempt() }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PaymentStatus.Succeeded, result.Status);
        Assert.Equal("sub_1", result.TransactionId);

        // Nothing was collected, so nothing may be reported as charged. Subtracting the expected tax from a
        // zero gross would settle the obligation for a negative amount.
        Assert.Equal(0m, result.Amount);
        Assert.Equal(0m, result.TaxAmount);
    }

    /// <summary>
    /// An "active" subscription whose invoice is still open has collected nothing. Treating it as paid would
    /// hand out a subscription for free.
    /// </summary>
    [Theory]
    [InlineData("incomplete")]
    [InlineData("past_due")]
    [InlineData("unpaid")]
    [InlineData("active")]
    public async Task VerifyAsync_WhenTheFirstInvoiceIsUnpaid_StaysOutstanding(string status)
    {
        // Arrange
        var provider = CreateProvider(new SubscriptionDetails
        {
            Id = "sub_1",
            Status = status,
            Currency = "USD",
            LatestInvoicePaid = false,
        });

        // Act
        var result = await provider.VerifyAsync(new VerifyPaymentContext { Attempt = CreateAttempt() }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PaymentStatus.Unknown, result.Status);
    }

    [Theory]
    [InlineData("canceled")]
    [InlineData("incomplete_expired")]
    public async Task VerifyAsync_WhenTheAgreementIsDead_Fails(string status)
    {
        // Arrange
        var provider = CreateProvider(new SubscriptionDetails
        {
            Id = "sub_1",
            Status = status,
            Currency = "USD",
            LatestInvoicePaid = false,
        });

        // Act
        var result = await provider.VerifyAsync(new VerifyPaymentContext { Attempt = CreateAttempt() }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PaymentStatus.Failed, result.Status);

        // Issue 1798, item 4: it ended, but no card was declined.
        Assert.True(result.EndedWithoutDecline);
    }

    /// <summary>
    /// A transient read failure is not an authoritative outcome. Reporting failure would abandon a checkout
    /// whose payment may have gone through.
    /// </summary>
    [Fact]
    public async Task VerifyAsync_WhenStripeIsUnreachable_StaysOutstanding()
    {
        // Arrange
        var subscriptionService = new Mock<IStripeSubscriptionService>();
        subscriptionService
            .Setup(service => service.GetAsync(It.IsAny<string>()))
            .ThrowsAsync(new HttpRequestException("Stripe is unreachable."));

        var provider = CreateProvider(subscriptionService.Object);

        // Act
        var result = await provider.VerifyAsync(new VerifyPaymentContext { Attempt = CreateAttempt() }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PaymentStatus.Unknown, result.Status);
        Assert.True(result.CouldNotCheck);
    }

    /// <summary>
    /// Rolling back a checkout must end the agreement, not merely stop tracking it, or the customer keeps
    /// being billed for something they never received.
    /// </summary>
    [Fact]
    public async Task CancelAsync_ForASubscriptionReference_CancelsTheAgreement()
    {
        // Arrange
        CancelSubscriptionRequest captured = null;

        var subscriptionService = new Mock<IStripeSubscriptionService>();
        subscriptionService
            .Setup(service => service.CancelAsync(It.IsAny<CancelSubscriptionRequest>()))
            .ReturnsAsync((CancelSubscriptionRequest request) =>
            {
                captured = request;

                return new SubscriptionDetails { Id = "sub_1" };
            });

        var provider = CreateProvider(subscriptionService.Object);

        // Act
        var result = await provider.CancelAsync(new CancelPaymentContext { Attempt = CreateAttempt() }, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal("sub_1", captured.SubscriptionId);
        Assert.False(captured.AtPeriodEnd);
        Assert.Equal("cancel_attempt-1", captured.IdempotencyKey);
    }

    /// <summary>
    /// A checkout nobody finished is closed only when nothing was paid and nothing is on its way, so an agreement that may
    /// have taken money, or can't be read, is left alone.
    /// </summary>
    [Theory]
    [InlineData("incomplete", "requires_payment_method", true, true)]
    [InlineData("incomplete", null, true, true)]
    [InlineData("incomplete_expired", "canceled", true, false)]
    [InlineData("incomplete", "processing", false, false)]
    [InlineData("incomplete", "succeeded", false, false)]
    [InlineData("active", "requires_payment_method", false, false)]
    [InlineData("past_due", "requires_payment_method", false, false)]
    [InlineData("trialing", null, false, false)]
    [InlineData(null, null, false, false)]
    public async Task CancelAsync_WhenOnlyAnUnpaidAgreementMayBeCanceled_LeavesAnyOtherAlone(string status, string payment, bool closes, bool cancels)
    {
        // Arrange: no status stands for a Stripe that can't be reached.
        var subscriptions = new Mock<IStripeSubscriptionService>();
        subscriptions
            .Setup(service => service.GetAsync("sub_1"))
            .Returns(() => status is null
                ? Task.FromException<SubscriptionDetails>(new HttpRequestException("Stripe is unreachable."))
                : Task.FromResult(new SubscriptionDetails { Id = "sub_1", Status = status, Currency = "USD", LatestPaymentId = payment is null ? "in_1" : "pi_1" }));
        subscriptions.Setup(service => service.CancelAsync(It.IsAny<CancelSubscriptionRequest>())).ReturnsAsync(new SubscriptionDetails { Id = "sub_1" });

        var payments = new Mock<IStripePaymentIntentService>();
        payments.Setup(service => service.RetrieveAsync(It.IsAny<RetrievePaymentIntentRequest>())).ReturnsAsync(new PaymentIntentDetails { Id = "pi_1", Status = payment });

        // Act
        var result = await CreateProvider(subscriptions.Object, payments.Object).CancelAsync(new CancelPaymentContext { Attempt = CreateAttempt(), VoidOnly = true }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(closes, result.Succeeded);
        subscriptions.Verify(service => service.CancelAsync(It.IsAny<CancelSubscriptionRequest>()), cancels ? Times.Once() : Times.Never());
    }

    /// <summary>
    /// Issue 1798, item 11: "cancel only if unpaid" of a subscription read the subscription but not its first payment, so
    /// one the buyer was approving at their bank (3-D Secure), or that was processing, was canceled under them. Only a first
    /// payment that waits for another card is canceled.
    /// </summary>
    [Theory]
    [InlineData("requires_payment_method", true)]
    [InlineData("requires_action", false)]
    [InlineData("processing", false)]
    [InlineData("requires_capture", false)]
    [InlineData("succeeded", false)]
    [InlineData(null, true)]
    public async Task CancelAsync_OnlyIfUnpaid_ReadsTheFirstPaymentOfTheAgreement(string payment, bool cancels)
    {
        // Arrange: no payment stands for a first invoice Stripe made no payment for yet.
        var subscriptions = new Mock<IStripeSubscriptionService>();
        subscriptions
            .Setup(service => service.GetAsync("sub_1"))
            .ReturnsAsync(new SubscriptionDetails { Id = "sub_1", Status = "incomplete", Currency = "USD", LatestPaymentId = payment is null ? "in_1" : "pi_1" });
        subscriptions.Setup(service => service.CancelAsync(It.IsAny<CancelSubscriptionRequest>())).ReturnsAsync(new SubscriptionDetails { Id = "sub_1" });

        var payments = new Mock<IStripePaymentIntentService>();
        payments.Setup(service => service.RetrieveAsync(It.IsAny<RetrievePaymentIntentRequest>())).ReturnsAsync(new PaymentIntentDetails { Id = "pi_1", Status = payment });

        // Act
        var result = await CreateProvider(subscriptions.Object, payments.Object).CancelAsync(new CancelPaymentContext { Attempt = CreateAttempt(), VoidOnly = true, OnlyIfUnpaid = true }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(cancels, result.Succeeded);
        subscriptions.Verify(service => service.CancelAsync(It.IsAny<CancelSubscriptionRequest>()), cancels ? Times.Once() : Times.Never());
    }

    /// <summary>
    /// Issue 1798, item 1: a buyer whose one-time payment was declined is asked to pay again while the plan beside it only
    /// waits for their card too. Stripe shows that on the plan's first payment, not on the subscription.
    /// </summary>
    [Theory]
    [InlineData("requires_payment_method", true)]
    [InlineData("requires_confirmation", true)]
    [InlineData("requires_action", false)]
    [InlineData("processing", false)]
    [InlineData(null, false)]
    public async Task VerifyAsync_OfAnUnpaidAgreement_SaysWhetherItOnlyWaitsForThePayer(string payment, bool awaitsPayer)
    {
        // Arrange
        var subscriptions = new Mock<IStripeSubscriptionService>();
        subscriptions
            .Setup(service => service.GetAsync("sub_1"))
            .ReturnsAsync(new SubscriptionDetails { Id = "sub_1", Status = "incomplete", Currency = "USD", LatestPaymentId = payment is null ? null : "pi_1" });

        var payments = new Mock<IStripePaymentIntentService>();
        payments.Setup(service => service.RetrieveAsync(It.IsAny<RetrievePaymentIntentRequest>())).ReturnsAsync(new PaymentIntentDetails { Id = "pi_1", Status = payment });

        // Act
        var result = await CreateProvider(subscriptions.Object, payments.Object).VerifyAsync(new VerifyPaymentContext { Attempt = CreateAttempt() }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((PaymentStatus.Unknown, awaitsPayer), (result.Status, result.AwaitsPayer));
    }

    private static PaymentAttempt CreateAttempt()
        => new()
        {
            ItemId = "attempt-1",
            SessionId = "session-1",
            ProviderKey = StripeConstants.ProcessorKey,
            ObligationId = "recurring",

            // A Stripe subscription id is what tells the adapter this obligation is an agreement rather than
            // a single charge.
            ProviderReference = "sub_1",
            Currency = "USD",
            ExpectedAmount = 20m,
            ExpectedTaxAmount = 2m,
        };

    private static StripeCheckoutPaymentProvider CreateProvider(SubscriptionDetails details)
    {
        var subscriptionService = new Mock<IStripeSubscriptionService>();
        subscriptionService
            .Setup(service => service.GetAsync(It.IsAny<string>()))
            .ReturnsAsync(details);

        return CreateProvider(subscriptionService.Object);
    }

    private static StripeCheckoutPaymentProvider CreateProvider(IStripeSubscriptionService subscriptionService, IStripePaymentIntentService paymentIntentService = null)
        => new(
            paymentIntentService ?? Mock.Of<IStripePaymentIntentService>(),
            Mock.Of<IStripePaymentMethodService>(),
            subscriptionService,
            Mock.Of<IStripeRefundService>(),
            new StripeCheckoutCustomerResolver(Mock.Of<IStripeCustomerService>()),
            Mock.Of<IStripeWalletService>(),
            new InMemoryPaymentRefundStore(),
            new TestClock(DateTime.UtcNow),
            NullLogger<StripeCheckoutPaymentProvider>.Instance,
            new PassThroughStringLocalizer<StripeCheckoutPaymentProvider>());
}
