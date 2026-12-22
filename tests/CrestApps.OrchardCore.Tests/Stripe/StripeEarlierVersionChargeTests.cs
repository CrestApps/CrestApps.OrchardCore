using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Models;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Doubles;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Stripe;

namespace CrestApps.OrchardCore.Tests.Stripe;

/// <summary>
/// A charge of a saved payment method made before the site recorded on the payment that it was made without the payer. Stripe
/// keeps that with the charge itself, so one it is still processing counts as money on its way after the update too.
/// </summary>
public sealed class StripeEarlierVersionChargeTests
{
    [Theory]
    [InlineData("processing", "true", PaymentAttemptState.Pending, true)]
    [InlineData("processing", null, PaymentAttemptState.Pending, false)]
    [InlineData("requires_payment_method", "true", PaymentAttemptState.Failed, false)]
    [InlineData("requires_payment_method", null, PaymentAttemptState.Pending, false)]
    public async Task ReconcileAsync_ForAnAcceptedChargeOfAnEarlierVersion_ReadsFromStripeThatItWasMadeWithoutThePayer(string status, string offSession, PaymentAttemptState expected, bool isInFlight)
    {
        // Arrange
        var attempt = new PaymentAttempt
        {
            ItemId = "attempt1",
            SessionId = "session-1",
            ObligationId = "onetime",
            ProviderKey = StripeConstants.ProcessorKey,
            ProviderReference = "pi_1",
            Currency = "USD",
            ExpectedAmount = 50m,
            State = PaymentAttemptState.Pending,
        };
        var attempts = new InMemoryPaymentAttemptStore(attempt);
        var resolver = new CheckoutPaymentProviderResolver([CreateProvider(status, offSession)]);
        var service = new CheckoutReconciliationService(attempts, resolver, new TestClock(DateTime.UtcNow), NullLogger<CheckoutReconciliationService>.Instance);

        // Act
        await service.ReconcileAsync(new CheckoutSession { SessionId = "session-1", Currency = "USD" }, ["onetime"], TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal((expected, isInFlight), (attempt.State, attempt.IsInFlight()));
        Assert.Equal(offSession is not null, attempt.IsOffSession);
    }

    private static StripeCheckoutPaymentProvider CreateProvider(string status, string offSession)
    {
        var metadata = new JsonObject { ["checkout_attempt_id"] = "attempt1" };

        if (offSession is not null)
        {
            metadata["off_session"] = offSession;
        }

        var intent = new JsonObject
        {
            ["id"] = "pi_1",
            ["object"] = "payment_intent",
            ["status"] = status,
            ["amount"] = 5000,
            ["currency"] = "usd",
            ["metadata"] = metadata,
        };
        var client = new StripeClient("sk_test_earlier", httpClient: new SystemNetHttpClient(new HttpClient(new IntentHandler(intent.ToJsonString())), maxNetworkRetries: 0));

        return new StripeCheckoutPaymentProvider(
            new StripePaymentIntentService(client),
            Mock.Of<IStripePaymentMethodService>(),
            Mock.Of<IStripeSubscriptionService>(),
            Mock.Of<IStripeRefundService>(),
            new StripeCheckoutCustomerResolver(Mock.Of<IStripeCustomerService>()),
            Mock.Of<IStripeWalletService>(),
            new InMemoryPaymentRefundStore(),
            new TestClock(DateTime.UtcNow),
            NullLogger<StripeCheckoutPaymentProvider>.Instance,
            new PassThroughStringLocalizer<StripeCheckoutPaymentProvider>());
    }

    private sealed class IntentHandler : HttpMessageHandler
    {
        private readonly string _intent;

        public IntentHandler(string intent)
        {
            _intent = intent;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(_intent, Encoding.UTF8, "application/json") });
    }
}
