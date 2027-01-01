using CrestApps.OrchardCore.Bookings;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Orders.Controllers;
using CrestApps.OrchardCore.Orders.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Controllers;
using static CrestApps.OrchardCore.Tests.Throttling.LimitedRequests;

namespace CrestApps.OrchardCore.Tests.Throttling;

/// <summary>
/// The request limits a store has with Orchard Core's Rate Limits feature on (#1798). Behind a proxy whose forwarded address
/// no one applied they counted every guest by the proxy's address, so one guest used up everybody's.
/// </summary>
public sealed class SharedNetworkGroupLimitTests
{
    /// <summary>
    /// The guests there count together, whatever checkout a request names: a made-up one is as good as a real one here. The
    /// discount link, which names none, counts with them.
    /// </summary>
    [Theory]
    [InlineData(UnappliedProxy)]
    [InlineData(SocketProxy)]
    public void Codes_OfGuests_AreCountedTogether_BehindAProxyNoOneApplied(string proxy)
    {
        // Arrange
        using var limiter = CreateGroupLimiter(new PaymentRateLimitsStartup(), CheckoutConstants.RateLimitGroups.Code);

        // Act
        var requests = Enumerable.Range(0, 201).Select(i => limiter.TrySend(i % 2 == 0 ? ForCheckout(proxy, "checkout-" + i) : Create(proxy))).ToArray();

        // Assert: a customer who signed in has a limit of their own, as before.
        Assert.All(requests.Take(200), Assert.True);
        Assert.False(requests[^1]);
        Assert.True(limiter.TrySend(ForCheckout(proxy, "checkout-a", "ana")));
        Assert.True(limiter.TrySend(ForCheckout(OtherPrivateAddress, "checkout-b")));
    }

    [Fact]
    public void Codes_OfAVisitorWithAnAddressOfTheirOwn_AreCountedAsBefore()
    {
        // Arrange
        using var limiter = CreateGroupLimiter(new PaymentRateLimitsStartup(), CheckoutConstants.RateLimitGroups.Code);

        // Act
        var guest = Enumerable.Range(0, 21).Select(i => limiter.TrySend(ForCheckout(PublicAddress, "checkout-" + i))).ToArray();
        var signedIn = Enumerable.Range(0, 21).Select(i => limiter.TrySend(ForCheckout(PublicAddress, "checkout-" + i, "ana"))).ToArray();

        // Assert: a guest by their network and a customer by their account, whatever checkout they name.
        Assert.All(guest.Take(20), Assert.True);
        Assert.False(guest[^1]);
        Assert.All(signedIn.Take(20), Assert.True);
        Assert.False(signedIn[^1]);
    }

    /// <summary>
    /// The page of a transaction's pay link is in the checkout pages' group and names no checkout.
    /// </summary>
    [Theory]
    [InlineData(UnappliedProxy)]
    [InlineData(SocketProxy)]
    public void ThePayPage_TakesMoreRequests_BehindAProxyNoOneApplied(string proxy)
    {
        // Arrange
        using var limiter = CreateGroupLimiter(new PaymentRateLimitsStartup(), CheckoutConstants.RateLimitGroups.Checkout);

        // Act
        var requests = Enumerable.Range(0, 1201).Select(i => limiter.TrySend(ForPayLink(proxy, "link-" + i))).ToArray();

        // Assert
        Assert.All(requests.Take(1200), Assert.True);
        Assert.False(requests[^1]);
        Assert.True(limiter.TrySend(ForPayLink(proxy, "link-a", "ana")));
        Assert.True(limiter.TrySend(ForPayLink(OtherPrivateAddress, "link-b")));
    }

    /// <summary>
    /// The pages of a checkout are still counted by the checkout there, and don't use up the pay page's limit.
    /// </summary>
    [Fact]
    public void ACheckoutsPages_AreCountedByThemselves_BehindAProxyNoOneApplied()
    {
        // Arrange
        using var limiter = CreateGroupLimiter(new PaymentRateLimitsStartup(), CheckoutConstants.RateLimitGroups.Checkout);

        // Act
        var requests = Enumerable.Range(0, 121).Select(_ => limiter.TrySend(ForCheckout(UnappliedProxy, "checkout-a"))).ToArray();

        // Assert
        Assert.All(requests.Take(120), Assert.True);
        Assert.False(requests[^1]);
        Assert.True(limiter.TrySend(ForCheckout(UnappliedProxy, "checkout-b")));
        Assert.True(limiter.TrySend(ForPayLink(UnappliedProxy, "link-a")));
    }

    [Fact]
    public void ThePayPage_OfAVisitorWithAnAddressOfTheirOwn_IsCountedAsBefore()
    {
        // Arrange
        using var limiter = CreateGroupLimiter(new PaymentRateLimitsStartup(), CheckoutConstants.RateLimitGroups.Checkout);

        // Act: the visitor's checkout pages count with it.
        var requests = Enumerable.Range(0, 121).Select(i => limiter.TrySend(i % 2 == 0 ? ForPayLink(PublicAddress, "link-" + i) : ForCheckout(PublicAddress, "checkout-" + i))).ToArray();

        // Assert
        Assert.All(requests.Take(120), Assert.True);
        Assert.False(requests[^1]);
    }

    [Theory]
    [InlineData(UnappliedProxy)]
    [InlineData(SocketProxy)]
    public void OrderAccounts_AreCountedApartFromOrderLookups_BehindAProxyNoOneApplied(string proxy)
    {
        // Arrange
        using var limiter = CreateGroupLimiter(new CrestApps.OrchardCore.Orders.RateLimitsStartup(), OrderConstants.FindRateLimitGroup);

        // Act
        var accounts = Enumerable.Range(0, 241).Select(_ => limiter.TrySend(ForOrders(proxy, typeof(OrderAccountController)))).ToArray();
        var lookups = Enumerable.Range(0, 11).Select(_ => limiter.TrySend(ForOrders(proxy, typeof(OrderViewController)))).ToArray();

        // Assert: the lookups' limit is the one they had.
        Assert.All(accounts.Take(240), Assert.True);
        Assert.False(accounts[^1]);
        Assert.All(lookups.Take(10), Assert.True);
        Assert.False(lookups[^1]);
        Assert.True(limiter.TrySend(ForOrders(OtherPrivateAddress, typeof(OrderAccountController))));
    }

    [Fact]
    public void OrderAccounts_OfAVisitorWithAnAddressOfTheirOwn_CountWithTheirLookups()
    {
        // Arrange
        using var limiter = CreateGroupLimiter(new CrestApps.OrchardCore.Orders.RateLimitsStartup(), OrderConstants.FindRateLimitGroup);

        // Act
        var requests = Enumerable.Range(0, 11).Select(i => limiter.TrySend(ForOrders(PublicAddress, i % 2 == 0 ? typeof(OrderAccountController) : typeof(OrderViewController)))).ToArray();

        // Assert
        Assert.All(requests.Take(10), Assert.True);
        Assert.False(requests[^1]);
    }

    [Theory]
    [InlineData(UnappliedProxy, 50)]
    [InlineData(SocketProxy, 50)]
    [InlineData(PublicAddress, 10)]
    public void Waitlists_TakeMoreRequestsFromAnAddressEverybodyMayShare(string address, int limit)
    {
        // Arrange
        using var limiter = CreateGroupLimiter(new CrestApps.OrchardCore.Bookings.RateLimitsStartup(), BookingsConstants.WaitlistRateLimitGroup);

        // Act: signed in or not, as before.
        var requests = Enumerable.Range(0, limit + 1).Select(i => limiter.TrySend(Create(address, i % 2 == 0 ? null : "customer-" + i))).ToArray();

        // Assert
        Assert.All(requests.Take(limit), Assert.True);
        Assert.False(requests[^1]);
    }

    private static DefaultHttpContext ForCheckout(string address, string checkoutId, string userName = null)
    {
        var httpContext = Create(address, userName);
        httpContext.Request.RouteValues["id"] = checkoutId;

        return httpContext;
    }

    private static DefaultHttpContext ForPayLink(string address, string token, string userName = null)
    {
        var httpContext = Create(address, userName);
        httpContext.Request.RouteValues["token"] = token;

        return httpContext;
    }

    private static DefaultHttpContext ForOrders(string address, Type controller)
    {
        var httpContext = Create(address);
        httpContext.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new ControllerActionDescriptor { ControllerTypeInfo = System.Reflection.IntrospectionExtensions.GetTypeInfo(controller) }), "orders"));

        return httpContext;
    }
}
