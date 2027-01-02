using System.Net;
using System.Text;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Models;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Tests.Checkout;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using CrestApps.OrchardCore.Transactions.Models;
using CrestApps.OrchardCore.Transactions.Services;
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
        var result = await Create(stripe).CancelAsync(Context(voidOnly: true), TestContext.Current.CancellationToken);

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
        var result = await Create(stripe).CancelAsync(Context(voidOnly: true), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task ANeverRefundCancel_OfAWaitingReaderPayment_CancelsIt()
    {
        // Arrange
        var stripe = new StripeHandler { Status = "requires_payment_method" };

        // Act
        var result = await Create(stripe).CancelAsync(Context(voidOnly: true), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal("canceled", stripe.Status);
    }

    /// <summary>
    /// Issue 1798, item 11: a sale voided just after the reader took the card was recorded as canceled, and nobody knew that
    /// the buyer had paid. The payment is recorded as taken, which it is, so the sweep doesn't ask to cancel it for good, and
    /// staff are told to refund it. A cancel that must never refund only leaves the payment alone.
    /// </summary>
    [Theory]
    [InlineData(false, PaymentAttemptState.Succeeded, 1)]
    [InlineData(true, PaymentAttemptState.Pending, 0)]
    public async Task ACancel_OfAReaderPaymentThatWasTaken_RecordsItAsTaken_AndTellsStaff(bool voidOnly, PaymentAttemptState expected, int expectedIssues)
    {
        // Arrange
        var issues = new List<PaymentIssue>();
        var context = Context(voidOnly);
        var attempts = new InMemoryPaymentAttemptStore(context.Attempt);

        // Act
        var result = await Create(new StripeHandler { Status = "succeeded" }, attempts, Recorder(issues, records: true)).CancelAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.Equal((expected, voidOnly ? null : "pi_1", voidOnly ? 0m : 25m), (context.Attempt.State, context.Attempt.TransactionId, context.Attempt.ConfirmedAmount));
        Assert.Equal(expectedIssues, issues.Count);
        Assert.All(issues, issue => Assert.Equal((PaymentIssueKinds.RefundFailed, "pi_1", 25m), (issue.Kind, issue.ProviderReference, issue.Amount)));
    }

    /// <summary>
    /// When staff couldn't be told, the payment stays open, so the next sweep tries again.
    /// </summary>
    [Fact]
    public async Task ACancel_OfAReaderPaymentThatWasTaken_StaysOpen_WhenStaffCouldNotBeTold()
    {
        // Arrange
        var context = Context(voidOnly: false);

        // Act
        await Create(new StripeHandler { Status = "succeeded" }, new InMemoryPaymentAttemptStore(context.Attempt), Recorder([], records: false)).CancelAsync(context, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(PaymentAttemptState.Pending, context.Attempt.State);
    }

    /// <summary>
    /// Issue 1798, item 11: canceling a sale whose card Stripe was still taking answered "canceled" after Stripe refused, so
    /// the payment was recorded as canceled and the buyer paid. What Stripe says of the payment is what is answered now.
    /// </summary>
    [Theory]
    [InlineData("processing", false)]
    [InlineData("canceled", true)]
    [InlineData("requires_payment_method", true)]
    public async Task ACancel_OfAReaderPayment_AnswersWhatBecameOfThePayment(string status, bool canceled)
    {
        // Arrange
        var stripe = new StripeHandler { Status = status };

        // Act
        var result = await Create(stripe).CancelAsync(Context(voidOnly: false), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(canceled, result.Succeeded);
    }

    /// <summary>
    /// The store uses another Stripe account since, or live keys, which doesn't know the payment: asking it again never changes
    /// that, so a voided sale's payment doesn't stay open for good. A cancel that must never lose a payment the buyer made
    /// still says that it isn't known to be canceled.
    /// </summary>
    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task ACancel_OfAReaderPaymentStripeDoesNotKnow_EndsIt_UnlessItMustNeverLoseOne(bool voidOnly, bool canceled)
    {
        // Arrange
        var stripe = new StripeHandler { Status = "missing" };

        // Act
        var result = await Create(stripe).CancelAsync(Context(voidOnly), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(canceled, result.Succeeded);
    }

    /// <summary>
    /// Issue 1798, item 4: a reader payment that was canceled had no card declined.
    /// </summary>
    [Fact]
    public async Task VerifyAsync_OfACanceledReaderPayment_SaysThatNoCardWasDeclined()
    {
        // Arrange
        var stripe = new StripeHandler { Status = "canceled" };

        // Act
        var result = await Create(stripe).VerifyAsync(new VerifyPaymentContext { Attempt = Context(voidOnly: false).Attempt }, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.EndedWithoutDecline);
    }

    private static IPaymentIssueRecorder Recorder(List<PaymentIssue> issues, bool records)
    {
        var recorder = new Mock<IPaymentIssueRecorder>();
        recorder.Setup(value => value.RecordAsync(It.IsAny<PaymentIssue>(), It.IsAny<CancellationToken>()))
            .Callback((PaymentIssue issue, CancellationToken _) => issues.Add(issue))
            .ReturnsAsync(records);

        return recorder.Object;
    }

    private static CancelPaymentContext Context(bool voidOnly)
        => new()
        {
            Attempt = new PaymentAttempt { ItemId = "attempt-1", SessionId = "session-1", ProviderReference = "pi_1", ExpectedAmount = 25m, Currency = "USD", State = PaymentAttemptState.Pending },
            Reason = "The checkout expired before it was completed.",
            VoidOnly = voidOnly,
        };

    private static StripeTerminalPaymentProvider Create(StripeHandler handler, IPaymentAttemptStore attempts = null, IPaymentIssueRecorder issues = null)
        => new(
            new StripeClient("sk_test_terminal", httpClient: new SystemNetHttpClient(new HttpClient(handler), maxNetworkRetries: 0)),
            Mock.Of<IOptionsMonitor<StripeOptions>>(monitor => monitor.CurrentValue == new StripeOptions()),
            Mock.Of<IStripeRefundService>(),
            attempts ?? new InMemoryPaymentAttemptStore(),
            NullLogger<StripeTerminalPaymentProvider>.Instance,
            new PassThroughStringLocalizer<StripeTerminalPaymentProvider>(),
            issues);

    // Answers the PaymentIntent read and cancel as Stripe does: only a payment waiting for a card or an action is canceled.
    private sealed class StripeHandler : HttpMessageHandler
    {
        public string Status { get; set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri.AbsolutePath;

            if (Status == "missing")
            {
                return Task.FromResult(Json(HttpStatusCode.NotFound, """{"error":{"type":"invalid_request_error","code":"resource_missing","message":"No such payment_intent: 'pi_1'."}}"""));
            }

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
            => $$"""{"id":"pi_1","object":"payment_intent","status":"{{Status}}","currency":"usd","amount":2500,"amount_received":{{(Status == "succeeded" ? 2500 : 0)}}}""";

        private static HttpResponseMessage Json(HttpStatusCode status, string body)
            => new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
    }
}
