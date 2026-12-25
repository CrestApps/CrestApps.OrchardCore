using System.Net;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.Core.Throttling;
using CrestApps.OrchardCore.Subscriptions.Controllers;
using CrestApps.OrchardCore.Subscriptions.Endpoints;
using CrestApps.OrchardCore.Subscriptions.Models;
using CrestApps.OrchardCore.Subscriptions.Services;
using CrestApps.OrchardCore.Tests.Taxation.Fakes;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrestApps.OrchardCore.Tests.Subscriptions;

/// <summary>
/// Review 11 (M-agent-installment-network): an installment plan's down payment began with no client network, so the
/// card-testing limits on a network (declines counted per network, refused once they reach the limit) never applied to a
/// card typed in on that page.
/// </summary>
public sealed class InstallmentDownPaymentNetworkKeyTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("staff-1")]
    public async Task BeginningADownPayment_PassesTheRequestsClient_ToTheCheckout(string staffUserId)
    {
        var begun = await BeginAsync(staffUserId, "203.0.113.7", forwardedHeader: false);

        // Assert: BeginAsync checks the key. Round 2 (Mild): a card typed in by staff counts for that staff member, so
        // colleagues in one office don't share one network's declines.
        Assert.NotNull(begun);
        Assert.False(begun.ClientNetworkIsProxy);
    }

    /// <summary>
    /// RL-2 owner decision (b), round 5: the down-payment begin kept no proxy flag, so behind a private proxy that no one
    /// applied, its declines still blocked the proxy's network for every buyer. It is set as on the other begins; a staff
    /// member's own key is never a shared proxy. Round 8: it is decided from the connection alone, so a private connection
    /// with no X-Forwarded-For (a load balancer that adds none) is one too.
    /// </summary>
    [Theory]
    [InlineData(null, "10.0.0.2", true, true)]
    [InlineData(null, "203.0.113.7", true, false)]
    [InlineData(null, "10.0.0.2", false, true)]
    [InlineData(null, "203.0.113.7", false, false)]
    [InlineData("staff-1", "10.0.0.2", true, false)]
    [InlineData("staff-1", "10.0.0.2", false, false)]
    public async Task BeginningADownPayment_ThroughAPrivateProxyNoOneApplied_SaysTheNetworkIsAProxy(string staffUserId, string remoteAddress, bool forwardedHeader, bool expected)
    {
        var begun = await BeginAsync(staffUserId, remoteAddress, forwardedHeader);

        Assert.NotNull(begun);
        Assert.Equal(expected, begun.ClientNetworkIsProxy);
    }

    private static async Task<BeginPaymentOptions> BeginAsync(string staffUserId, string remoteAddress, bool forwardedHeader)
    {
        // Arrange
        var plan = new InstallmentPlan
        {
            ItemId = "plan-1",
            Status = InstallmentPlanStatus.Draft,
            DownPaymentSessionId = "session-1",
        };

        var plans = new Mock<IInstallmentPlanStore>();
        plans.Setup(store => store.FindByIdAsync("plan-1", It.IsAny<CancellationToken>())).ReturnsAsync(plan);

        var provider = new Mock<ICheckoutPaymentProvider>();
        provider.SetupGet(value => value.Key).Returns("card");
        provider.SetupGet(value => value.Capabilities).Returns(new PaymentProviderCapabilities { SupportsSavedPaymentMethods = true, SupportsEmbeddedElements = true });

        var resolver = new Mock<ICheckoutPaymentProviderResolver>();
        resolver.Setup(value => value.GetProviders()).Returns([provider.Object]);

        var saved = new Mock<ICheckoutSavedPaymentMethodProvider>();
        saved.SetupGet(value => value.Key).Returns("card");

        BeginPaymentOptions begun = null;
        var engine = new Mock<ICheckoutEngine>();
        engine.Setup(value => value.BeginPaymentAsync("session-1", It.IsAny<BeginPaymentOptions>(), It.IsAny<CancellationToken>()))
            .Callback((string _, BeginPaymentOptions options, CancellationToken _) => begun = options)
            .ReturnsAsync(PaymentBeginOutcome.Failure("Declined."));

        var authorization = new Mock<IAuthorizationService>();
        authorization.Setup(value => value.AuthorizeAsync(It.IsAny<System.Security.Claims.ClaimsPrincipal>(), It.IsAny<object>(), It.IsAny<IEnumerable<IAuthorizationRequirement>>()))
            .ReturnsAsync(AuthorizationResult.Success());

        var httpContext = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider() };
        httpContext.Connection.RemoteIpAddress = IPAddress.Parse(remoteAddress);

        if (forwardedHeader)
        {
            httpContext.Request.Headers["X-Forwarded-For"] = "198.51.100.23";
        }

        if (staffUserId is not null)
        {
            httpContext.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity([new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, staffUserId), new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Name, staffUserId)], "Test"));
        }

        // Act
        await InstallmentPlanPaymentEndpoints.BeginPaymentAsync(
            "plan-1",
            new BeginDownPaymentRequest { ProviderKey = "card" },
            httpContext,
            authorization.Object,
            Mock.Of<IAntiforgery>(),
            plans.Object,
            engine.Object,
            resolver.Object,
            [saved.Object],
            new PassThroughStringLocalizer<InstallmentPlansController>());

        Assert.Equal(ClientNetworkKey.From(httpContext), begun?.ClientNetworkKey);
        Assert.Equal(staffUserId is null, string.Equals(ClientNetworkKey.FromAddress(remoteAddress), begun?.ClientNetworkKey, StringComparison.Ordinal));

        return begun;
    }
}
