using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Tests.Telephony.Doubles;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using OrchardCore;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// A guest's checkout belongs to the browser that holds its token, which travels in a cookie of the response that starts
/// the checkout. A response that has started can't carry it any more (#1787).
/// </summary>
public sealed class CheckoutSessionStoreGuestTokenTests
{
    private readonly EphemeralDataProtectionProvider _protection = new();

    /// <summary>
    /// The store assistant's chat and MCP calls answer on a response that is already being sent: starting the checkout
    /// threw "Headers are read-only, response has already started", so the shopper got no checkout link at all.
    /// </summary>
    [Fact]
    public async Task NewAsync_OnAResponseThatHasStarted_StartsACheckoutThatBelongsToNobody()
    {
        // Arrange
        var httpContext = new DefaultHttpContext();
        httpContext.Features.Set<IHttpResponseFeature>(new StartedResponseFeature());

        var store = CreateStore(httpContext, out var tokens);

        // Act
        var session = await store.NewAsync("Order", "order-1", cancellationToken: TestContext.Current.CancellationToken);

        // Assert: no token was given out, and without one nobody can prove the checkout is theirs.
        Assert.Null(session.OwnerId);
        Assert.Null(session.GuestTokenHash);
        Assert.False(tokens.Verify(CheckoutSessionStore.GuestTokenScope, session.SessionId, session.GuestTokenHash));
    }

    [Fact]
    public async Task NewAsync_OnAResponseThatHasNotStarted_GivesTheCheckoutToTheBrowser()
    {
        // Arrange
        var httpContext = new DefaultHttpContext();
        var store = CreateStore(httpContext, out var tokens);

        // Act
        var session = await store.NewAsync("Order", "order-1", cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(CheckoutConstants.GuestTokenCookieName, httpContext.Response.Headers.SetCookie.ToString(), StringComparison.Ordinal);
        Assert.True(tokens.Verify(CheckoutSessionStore.GuestTokenScope, session.SessionId, session.GuestTokenHash));
    }

    private CheckoutSessionStore CreateStore(HttpContext httpContext, out GuestSessionTokenManager tokens)
    {
        var accessor = new HttpContextAccessor { HttpContext = httpContext };

        tokens = new GuestSessionTokenManager(accessor, _protection, new StubClock(DateTime.UtcNow));

        return new CheckoutSessionStore(
            accessor,
            Mock.Of<IClientIPAddressAccessor>(),
            tokens,
            [],
            NullLogger<CheckoutSessionStore>.Instance,
            new StubClock(DateTime.UtcNow),
            Mock.Of<ISession>());
    }

    // As a web server's response once its first bytes are out: its headers can't be changed.
    private sealed class StartedResponseFeature : HttpResponseFeature
    {
        public StartedResponseFeature()
        {
            Headers = new HeaderDictionary { IsReadOnly = true };
        }

        public override bool HasStarted => true;
    }
}
