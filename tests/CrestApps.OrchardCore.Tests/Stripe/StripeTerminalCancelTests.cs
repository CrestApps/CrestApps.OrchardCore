using System.Net;
using System.Text;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Models;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Stripe;

namespace CrestApps.OrchardCore.Tests.Stripe;

/// <summary>
/// Review of round 4: a reader payment's cancel that must never refund took every refusal from Stripe as "the payment may
/// have been taken", including the refusal for a payment canceled already (on the reader, say). Such an attempt was never
/// marked canceled, so its expired checkout kept its stock for weeks. Stripe is answered by a handler that refuses to
/// cancel a payment that is not cancelable, as Stripe does.
/// </summary>
public sealed class StripeTerminalCancelTests
{
    [Fact]
    public async Task ANeverRefundCancel_OfAReaderPaymentCanceledAlready_Succeeds()
    {
        // Arrange
        var stripe = new StripeHandler { Status = "canceled" };

        // Act
        var result = await Create(stripe).CancelAsync(Context(neverRefund: true), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("succeeded")]
    [InlineData("processing")]
    public async Task ANeverRefundCancel_OfAReaderPaymentThatWasTaken_Fails(string status)
    {
        // Arrange
        var stripe = new StripeHandler { Status = status };

        // Act
        var result = await Create(stripe).CancelAsync(Context(neverRefund: true), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task ANeverRefundCancel_OfAWaitingReaderPayment_CancelsIt()
    {
        // Arrange
        var stripe = new StripeHandler { Status = "requires_payment_method" };

        // Act
        var result = await Create(stripe).CancelAsync(Context(neverRefund: true), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal("canceled", stripe.Status);
    }

    private static CancelPaymentContext Context(bool neverRefund)
        => new()
        {
            Attempt = new PaymentAttempt { ItemId = "attempt-1", ProviderReference = "pi_1", State = PaymentAttemptState.Pending },
            Reason = "The checkout expired before it was completed.",
            NeverRefund = neverRefund,
        };

    private static StripeTerminalPaymentProvider Create(StripeHandler handler)
        => new(
            new StripeClient("sk_test_terminal", httpClient: new SystemNetHttpClient(new HttpClient(handler), maxNetworkRetries: 0)),
            Mock.Of<IOptionsMonitor<StripeOptions>>(monitor => monitor.CurrentValue == new StripeOptions()),
            Mock.Of<IStripeRefundService>(),
            NullLogger<StripeTerminalPaymentProvider>.Instance,
            new PassThroughStringLocalizer<StripeTerminalPaymentProvider>());

    // Answers the PaymentIntent read and cancel as Stripe does: only a payment waiting for a card or an action is canceled.
    private sealed class StripeHandler : HttpMessageHandler
    {
        public string Status { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri.AbsolutePath;

            if (path == "/v1/payment_intents/pi_1/cancel")
            {
                if (Status is not ("requires_payment_method" or "requires_confirmation" or "requires_action" or "requires_capture"))
                {
                    return Task.FromResult(Json(HttpStatusCode.BadRequest, $$$"""{"error":{"type":"invalid_request_error","code":"payment_intent_unexpected_state","message":"This PaymentIntent's status is {{{Status}}}."}}"""));
                }

                Status = "canceled";

                return Task.FromResult(Json(HttpStatusCode.OK, Intent()));
            }

            if (path == "/v1/payment_intents/pi_1" && request.Method == HttpMethod.Get)
            {
                return Task.FromResult(Json(HttpStatusCode.OK, Intent()));
            }

            return Task.FromResult(Json(HttpStatusCode.NotFound, """{"error":{"type":"invalid_request_error","message":"Unexpected call."}}"""));
        }

        private string Intent()
            => $$"""{"id":"pi_1","object":"payment_intent","status":"{{Status}}","currency":"usd","amount":2500}""";

        private static HttpResponseMessage Json(HttpStatusCode status, string body)
            => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
