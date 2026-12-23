using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using CrestApps.OrchardCore.Stripe.Core.Models;
using CrestApps.OrchardCore.Stripe.Services;
using Stripe;

namespace CrestApps.OrchardCore.Tests.Stripe;

/// <summary>
/// A payment is charged at most once only if a retry after an unknown outcome reuses the idempotency key, and a retry
/// after a final refusal does not. These pin which of Stripe's answers are final, through the client that reads them.
/// </summary>
public sealed class StripeErrorFinalityTests
{
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "invalid_request_error", null)]
    [InlineData(HttpStatusCode.Forbidden, "invalid_request_error", null)]
    [InlineData(HttpStatusCode.Conflict, "invalid_request_error", "idempotency_key_in_use")]
    [InlineData(HttpStatusCode.Conflict, "idempotency_error", null)]
    [InlineData(HttpStatusCode.TooManyRequests, "invalid_request_error", "lock_timeout")]
    [InlineData(HttpStatusCode.TooManyRequests, "invalid_request_error", "rate_limit")]
    [InlineData(HttpStatusCode.TooManyRequests, "card_error", "card_decline_rate_limit_exceeded")]
    [InlineData(HttpStatusCode.InternalServerError, "api_error", null)]
    public async Task ChargeOffSessionAsync_WhenStripeAnswersWithoutDeciding_IsNotADecline(HttpStatusCode statusCode, string type, string code)
    {
        // Act
        var response = await ChargeAsync(statusCode, type, code);

        // Assert
        Assert.False(response.Succeeded);
        Assert.False(response.Declined);
        Assert.False(response.RequiresAuthentication);
    }

    [Fact]
    public async Task ChargeOffSessionAsync_WhenTheBankDeclines_IsADecline()
    {
        // Act
        var response = await ChargeAsync(HttpStatusCode.PaymentRequired, "card_error", "card_declined", "requires_payment_method");

        // Assert
        Assert.True(response.Declined);
        Assert.False(response.RefusedBeforeCharging);
        Assert.Equal("pi_1", response.PaymentIntentId);
    }

    [Fact]
    public async Task ChargeOffSessionAsync_WhenTheBankWantsTheCardholder_AsksForAuthentication()
    {
        // Act
        var response = await ChargeAsync(HttpStatusCode.PaymentRequired, "card_error", "authentication_required", "requires_payment_method");

        // Assert
        Assert.True(response.RequiresAuthentication);
    }

    [Fact]
    public async Task ChargeOffSessionAsync_WhenTheRequestIsWrong_SaysItWasRefusedBeforeCharging()
    {
        // Act: a parameter Stripe refuses, which it answers without looking for an earlier request with the same key.
        var response = await ChargeAsync(HttpStatusCode.BadRequest, "invalid_request_error", "resource_missing");

        // Assert
        Assert.True(response.Declined);
        Assert.True(response.RefusedBeforeCharging);
    }

    [Theory]
    [InlineData("succeeded")]
    [InlineData("processing")]
    public async Task ChargeOffSessionAsync_WhenTheErrorCarriesAPaymentThatWentThrough_IsNotADecline(string status)
    {
        // Act
        var response = await ChargeAsync(HttpStatusCode.BadRequest, "invalid_request_error", "payment_intent_unexpected_state", status);

        // Assert
        Assert.False(response.Declined);
    }

    [Fact]
    public void IsFinal_WithNoError_IsUnknown()
    {
        Assert.False(StripePaymentIntentService.IsFinal(null, HttpStatusCode.PaymentRequired));
    }

    private static async Task<ChargeOffSessionResponse> ChargeAsync(HttpStatusCode statusCode, string type, string code, string paymentIntentStatus = null)
    {
        var error = new JsonObject { ["type"] = type, ["code"] = code, ["message"] = "Stripe said no." };

        if (paymentIntentStatus is not null)
        {
            error["payment_intent"] = new JsonObject { ["id"] = "pi_1", ["object"] = "payment_intent", ["status"] = paymentIntentStatus };
        }

        var body = new JsonObject { ["error"] = error }.ToJsonString();
        var client = new StripeClient("sk_test_errors", httpClient: new SystemNetHttpClient(new HttpClient(new ErrorHandler(statusCode, body)), maxNetworkRetries: 0));

        return await new StripePaymentIntentService(client).ChargeOffSessionAsync(new ChargeOffSessionRequest
        {
            CustomerId = "cus_1",
            PaymentMethodId = "pm_1",
            Amount = 100m,
            Currency = "USD",
            IdempotencyKey = "attempt-1",
        });
    }

    private sealed class ErrorHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _statusCode;
        private readonly string _body;

        public ErrorHandler(HttpStatusCode statusCode, string body)
        {
            _statusCode = statusCode;
            _body = body;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(_statusCode) { Content = new StringContent(_body, Encoding.UTF8, "application/json") });
    }
}
