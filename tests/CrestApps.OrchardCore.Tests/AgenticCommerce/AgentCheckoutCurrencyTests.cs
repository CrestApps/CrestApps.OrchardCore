using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore.Modules;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// The store refuses a payment in another currency than the order's. An agent would be refused each time it tried again, so its
/// checkout lets go of the store checkout, and the items are priced again for the agent to look at.
/// </summary>
public sealed class AgentCheckoutCurrencyTests
{
    private const string Refusal = "This order can't be paid any more. Check out again.";

    /// <summary>
    /// Only a refusal that a new store checkout gets around lets go of the one the agent has, whatever else went wrong, and only
    /// when the payment the buyer may have opened in it can't be taken any more.
    /// </summary>
    [Theory]
    [InlineData(true, CheckoutCompletionStatus.Canceled, true)]
    [InlineData(true, CheckoutCompletionStatus.Pending, false)]
    [InlineData(true, CheckoutCompletionStatus.AlreadyCompleted, false)]
    [InlineData(false, CheckoutCompletionStatus.Canceled, false)]
    public async Task ACheckoutRefusedForItsCurrency_IsPricedAgain_UnlessItsPaymentMayStillBeTaken(bool requiresNewCheckout, CheckoutCompletionStatus closed, bool expected)
    {
        // Arrange: the agent ran 3-D Secure for the payment the buyer's bank asked about.
        var engine = new Mock<ICheckoutEngine>();
        engine
            .Setup(value => value.BeginPaymentAsync("session-1", It.IsAny<BeginPaymentOptions>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new PaymentBeginOutcome { ErrorMessage = Refusal, RequiresNewCheckout = requiresNewCheckout });
        engine
            .Setup(value => value.CloseUnpaidAsync("session-1", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new CheckoutCompletionResult { Status = closed });

        var authentication = new AgentPendingAuthentication { ProviderKey = "test" };
        var checkout = new AgentCheckout { ItemId = "checkout-1", CheckoutSessionId = "session-1", OrderId = "order-1", AppliedLines = "lines", Authentication = authentication };

        // Act
        await CreateService(engine.Object).PayInItsCurrencyAsync(checkout, new AgentCheckoutContext(), new AgentCheckoutView(), new AgentPayment { HandlerId = "test" }, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(expected ? null : "lines", checkout.AppliedLines);
        Assert.Equal(expected ? null : authentication, checkout.Authentication);
        Assert.Equal(expected ? AgentMessageCodes.PriceChanged : AgentMessageCodes.PaymentFailed, checkout.PaymentMessage.Code);
        Assert.Equal(expected ? "The total changed. Review the checkout and complete it again." : Refusal, checkout.PaymentMessage.Content);
        engine.Verify(value => value.CloseUnpaidAsync("session-1", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(requiresNewCheckout ? 1 : 0));
    }

    private static AgentCheckoutService CreateService(ICheckoutEngine engine)
    {
        var handler = new Mock<IAgentPaymentHandler>();
        handler
            .Setup(value => value.DescribeAsync(It.IsAny<AgentPaymentHandlerContext>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentPaymentHandlerDescriptor { Id = "test", Name = "test" });
        handler
            .Setup(value => value.PrepareAsync(It.IsAny<AgentPaymentHandlerContext>(), It.IsAny<AgentPayment>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentPaymentPreparation { Succeeded = true, ProviderKey = "test" });

        var siteService = new Mock<ISiteService>();
        siteService.Setup(service => service.GetSiteSettingsAsync()).ReturnsAsync(new SiteSettings { BaseUrl = "https://store.example" });

        var clock = Mock.Of<IClock>(value => value.UtcNow == new DateTime(2026, 11, 15, 12, 0, 0, DateTimeKind.Utc));

        return new AgentCheckoutService(
            store: null,
            sessions: null,
            engine,
            carts: null,
            orders: null,
            orderStore: null,
            orderLinks: [],
            coupons: [],
            steps: null,
            [handler.Object],
            completionGates: [],
            Mock.Of<ICheckoutPaymentProviderResolver>(),
            items: null,
            siteService.Object,
            new AgentSiteUrls(new HttpContextAccessor(), siteService.Object, new SignedTokenService(new EphemeralDataProtectionProvider(), clock)),
            locks: null,
            session: null,
            clock,
            NullLogger<AgentCheckoutService>.Instance,
            new PassThroughStringLocalizer<AgentCheckoutService>());
    }
}
