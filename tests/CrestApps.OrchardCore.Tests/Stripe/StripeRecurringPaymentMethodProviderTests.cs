using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Stripe.Core;
using CrestApps.OrchardCore.Stripe.Core.Models;
using CrestApps.OrchardCore.Stripe.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace CrestApps.OrchardCore.Tests.Stripe;

/// <summary>
/// A subscriber changes the card of a Stripe subscription on Stripe's own page: for the subscription's own customer, trusted
/// only when Stripe says the setup was begun for that subscription, and with the unpaid invoice tried again.
/// </summary>
public sealed class StripeRecurringPaymentMethodProviderTests
{
    private static readonly DateTime _start = new(2026, 2, 1, 0, 0, 0, DateTimeKind.Utc);

    private readonly Mock<IStripeSubscriptionService> _subscriptions = new();
    private readonly Mock<IStripePaymentMethodSetupService> _setups = new();

    [Fact]
    public async Task Begin_SendsTheSubscriberToStripe_ForTheSubscriptionsOwnCustomer()
    {
        // Arrange
        CreatePaymentMethodSetupRequest begun = null;
        _subscriptions.Setup(service => service.GetAsync("sub_1")).ReturnsAsync(new SubscriptionDetails { Id = "sub_1", CustomerId = "cus_1", Status = "past_due" });
        _setups
            .Setup(service => service.CreateAsync(It.IsAny<CreatePaymentMethodSetupRequest>()))
            .Callback((CreatePaymentMethodSetupRequest request) => begun = request)
            .ReturnsAsync(new CreatePaymentMethodSetupResponse { Id = "cs_1", Url = "https://checkout.stripe.com/c/pay/cs_1" });

        // Act
        var result = await Provider().BeginPaymentMethodChangeAsync(Context(), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal("https://checkout.stripe.com/c/pay/cs_1", result.RedirectUrl);
        Assert.Equal(("cus_1", "https://shop.test/done?session_id={CHECKOUT_SESSION_ID}", "sub_1"), (begun.CustomerId, begun.SuccessUrl, begun.Metadata["subscription_id"]));
    }

    [Theory]
    [InlineData("canceled")]
    [InlineData("incomplete_expired")]
    public async Task Begin_RefusesASubscriptionThatIsOverAtStripe(string status)
    {
        // Arrange
        _subscriptions.Setup(service => service.GetAsync("sub_1")).ReturnsAsync(new SubscriptionDetails { Id = "sub_1", CustomerId = "cus_1", Status = status });

        // Act
        var result = await Provider().BeginPaymentMethodChangeAsync(Context(), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        Assert.NotNull(result.ErrorMessage);
        _setups.VerifyNoOtherCalls();
    }

    [Theory]
    [InlineData("sub_of_someone_else", true, "pm_1")]
    [InlineData(null, true, "pm_1")]
    [InlineData("sub_1", false, "pm_1")]
    [InlineData("sub_1", true, null)]
    public async Task Complete_ChangesNothing_ForASetupOfAnotherSubscriptionOrWithoutACard(string subscriptionId, bool isComplete, string paymentMethodId)
    {
        // Arrange
        Return(subscriptionId, isComplete, paymentMethodId);

        // Act
        var result = await Provider().CompletePaymentMethodChangeAsync(Context("cs_1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result.Succeeded);
        _subscriptions.Verify(service => service.ChangePaymentMethodAsync(It.IsAny<ChangeSubscriptionPaymentMethodRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Complete_ReportsThePeriodThatWasPaid()
    {
        // Arrange
        Return("sub_1", isComplete: true, "pm_1");
        Change(new SubscriptionPaymentMethodChange { PaidInvoiceId = "in_1", AmountPaid = 25m, PeriodStartUtc = _start, PeriodEndUtc = _start.AddMonths(1) });

        // Act
        var result = await Provider().CompletePaymentMethodChangeAsync(Context("cs_1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Equal(new RecurringCyclePayment(_start, _start.AddMonths(1), 25m, "in_1"), result.Payment);
        _subscriptions.Verify(service => service.ChangePaymentMethodAsync(It.Is<ChangeSubscriptionPaymentMethodRequest>(request => request.SubscriptionId == "sub_1" && request.PaymentMethodId == "pm_1"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Complete_KeepsTheCard_AndLinksTheInvoice_WhenThePaymentFails()
    {
        // Arrange
        Return("sub_1", isComplete: true, "pm_1");
        Change(new SubscriptionPaymentMethodChange { PaymentFailed = true, InvoiceUrl = "https://invoice.stripe.com/i/1" });

        // Act
        var result = await Provider().CompletePaymentMethodChangeAsync(Context("cs_1"), TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result.Succeeded);
        Assert.Null(result.Payment);
        Assert.NotNull(result.PaymentError);
        Assert.Equal("https://invoice.stripe.com/i/1", result.PaymentUrl);
    }

    private void Return(string subscriptionId, bool isComplete, string paymentMethodId)
        => _setups.Setup(service => service.RetrieveAsync("cs_1")).ReturnsAsync(new PaymentMethodSetupDetails
        {
            IsComplete = isComplete,
            PaymentMethodId = paymentMethodId,
            Metadata = subscriptionId is null ? [] : new Dictionary<string, string> { ["subscription_id"] = subscriptionId },
        });

    private void Change(SubscriptionPaymentMethodChange change)
        => _subscriptions
            .Setup(service => service.ChangePaymentMethodAsync(It.IsAny<ChangeSubscriptionPaymentMethodRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(change);

    private static RecurringPaymentMethodContext Context(string setupId = null)
        => new()
        {
            ProviderSubscriptionId = "sub_1",
            Amount = 25m,
            Currency = "USD",
            ReturnUrl = "https://shop.test/done",
            CancelUrl = "https://shop.test/card",
            ProviderData = setupId is null ? new Dictionary<string, string>() : new Dictionary<string, string> { ["session_id"] = setupId },
        };

    private StripeRecurringPaymentMethodProvider Provider()
    {
        var options = new StripeOptions { ApiKey = "sk_test_1" };

        return new StripeRecurringPaymentMethodProvider(
            _subscriptions.Object,
            _setups.Object,
            Mock.Of<IOptionsMonitor<StripeOptions>>(monitor => monitor.CurrentValue == options),
            NullLogger<StripeRecurringPaymentMethodProvider>.Instance,
            new PassThroughStringLocalizer<StripeRecurringPaymentMethodProvider>());
    }
}
