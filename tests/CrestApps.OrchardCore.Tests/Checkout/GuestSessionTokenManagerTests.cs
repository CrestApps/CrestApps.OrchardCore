using CrestApps.OrchardCore.Core.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace CrestApps.OrchardCore.Tests.Checkout;

/// <summary>
/// The guest ownership token is what replaced an IP address and user agent as the proof that a guest owns a
/// pending checkout. These tests pin the property that made the change necessary: two visitors who look
/// identical on the wire must not be able to resume each other's sessions.
/// </summary>
public sealed class GuestSessionTokenManagerTests
{
    private static readonly GuestSessionTokenScope _scope = new(
        "checkout_owner",
        "CrestApps.Tests.GuestOwnership.v1",
        TimeSpan.FromDays(30));

    [Fact]
    public void Verify_ForTheBrowserThatWasIssuedTheToken_Succeeds()
    {
        // Arrange
        var protectionProvider = new EphemeralDataProtectionProvider();
        var issuingContext = new DefaultHttpContext();
        var manager = CreateManager(protectionProvider, issuingContext);

        // Act
        var hash = manager.Issue(_scope, "session-1");

        var returning = CreateReturningContext(issuingContext);
        var returningManager = CreateManager(protectionProvider, returning);

        // Assert
        Assert.NotNull(hash);
        Assert.True(returningManager.Verify(_scope, "session-1", hash));
    }

    /// <summary>
    /// This is the case the old check got wrong. Both visitors share a NAT address and a common browser, so
    /// an IP-and-user-agent comparison would have handed the second one the first one's checkout.
    /// </summary>
    [Fact]
    public void Verify_ForADifferentBrowser_Fails()
    {
        // Arrange
        var protectionProvider = new EphemeralDataProtectionProvider();
        var issuingContext = new DefaultHttpContext();
        var hash = CreateManager(protectionProvider, issuingContext).Issue(_scope, "session-1");

        // Act
        var stranger = CreateManager(protectionProvider, new DefaultHttpContext());

        // Assert
        Assert.False(stranger.Verify(_scope, "session-1", hash));
    }

    /// <summary>
    /// A session that replaced another one has its hash. The browser that has the first goes on with the second, also when it
    /// started as many others since as the cookie remembers. No other browser does.
    /// </summary>
    [Fact]
    public void CarryOver_ToASessionThatReplacedAnother_WorksInTheSameBrowserOnly()
    {
        // Arrange
        var protectionProvider = new EphemeralDataProtectionProvider();
        var issuingContext = new DefaultHttpContext();
        var manager = CreateManager(protectionProvider, issuingContext);
        var hash = manager.Issue(_scope, "session-1");

        for (var i = 1; i < _scope.MaxSessions; i++)
        {
            manager.Issue(_scope, "other-" + i);
        }

        // Act: one browser at a time, since a manager reads the request that was set last.
        var carried = manager.CarryOver(_scope, "session-2", hash);
        var carriedAnotherOnes = manager.CarryOver(_scope, "session-3", GuestSessionTokenManager.Hash("another token"));
        var carriedByAStranger = CreateManager(protectionProvider, new DefaultHttpContext()).CarryOver(_scope, "session-2", hash);

        // Assert
        var returning = CreateManager(protectionProvider, CreateReturningContext(issuingContext));

        Assert.True(carried);
        Assert.False(carriedAnotherOnes);
        Assert.False(carriedByAStranger);
        Assert.True(returning.Verify(_scope, "session-2", hash));
    }

    /// <summary>
    /// A session can be replaced again after the browser went on with the second one and has dropped the first one's entry.
    /// </summary>
    [Fact]
    public void CarryOver_AfterTheFirstEntryWasDropped_FindsTheTokenOfTheLastOne()
    {
        // Arrange
        var protectionProvider = new EphemeralDataProtectionProvider();
        var issuingContext = new DefaultHttpContext();
        var manager = CreateManager(protectionProvider, issuingContext);
        var hash = manager.Issue(_scope, "session-1");

        manager.CarryOver(_scope, "session-2", hash);

        for (var i = 1; i < _scope.MaxSessions; i++)
        {
            manager.Issue(_scope, "other-" + i);
        }

        Assert.False(manager.Verify(_scope, "session-1", hash));

        // Act
        manager.CarryOver(_scope, "session-3", hash);

        // Assert
        Assert.True(CreateManager(protectionProvider, CreateReturningContext(issuingContext)).Verify(_scope, "session-3", hash));
    }

    [Fact]
    public void Verify_WithAForgedCookie_Fails()
    {
        // Arrange
        var protectionProvider = new EphemeralDataProtectionProvider();
        var issuingContext = new DefaultHttpContext();
        var hash = CreateManager(protectionProvider, issuingContext).Issue(_scope, "session-1");

        var forged = new DefaultHttpContext();
        forged.Request.Headers.Cookie = $"{_scope.CookieName}=not-a-protected-payload";

        // Act
        var manager = CreateManager(protectionProvider, forged);

        // Assert
        Assert.False(manager.Verify(_scope, "session-1", hash));
    }

    /// <summary>
    /// A session with no stored hash predates the token, or was never issued one. Nobody may claim it.
    /// </summary>
    [Fact]
    public void Verify_WithNoStoredHash_Fails()
    {
        // Arrange
        var protectionProvider = new EphemeralDataProtectionProvider();
        var context = new DefaultHttpContext();
        var manager = CreateManager(protectionProvider, context);

        manager.Issue(_scope, "session-1");

        // Act & Assert
        Assert.False(manager.Verify(_scope, "session-1", null));
        Assert.False(manager.Verify(_scope, "session-1", string.Empty));
    }

    /// <summary>
    /// The token proves ownership of one specific session, not of every session the browser holds.
    /// </summary>
    [Fact]
    public void Verify_ForAnotherSessionId_Fails()
    {
        // Arrange
        var protectionProvider = new EphemeralDataProtectionProvider();
        var issuingContext = new DefaultHttpContext();
        var manager = CreateManager(protectionProvider, issuingContext);

        var firstHash = manager.Issue(_scope, "session-1");

        var returning = CreateReturningContext(issuingContext);
        var returningManager = CreateManager(protectionProvider, returning);

        // Act & Assert
        Assert.False(returningManager.Verify(_scope, "session-2", firstHash));
    }

    /// <summary>
    /// A token issued during a request is only in the response cookie. Later calls in the same request must still see
    /// it, or a record created a moment ago cannot be found again before the response is sent.
    /// </summary>
    [Fact]
    public void ATokenIssuedEarlierInTheSameRequest_IsSeenByLaterCalls()
    {
        // Arrange
        var protectionProvider = new EphemeralDataProtectionProvider();
        var context = new DefaultHttpContext();
        var manager = CreateManager(protectionProvider, context);

        // Act
        var firstHash = manager.Issue(_scope, "session-1");
        var secondHash = manager.Issue(_scope, "session-2");

        // Assert
        Assert.Equal(firstHash, manager.GetHash(_scope, "session-1"));
        Assert.True(manager.Verify(_scope, "session-1", firstHash));
        Assert.True(manager.Verify(_scope, "session-2", secondHash));

        // The response cookie, which is the last one written, still carries both tokens to the next request.
        var returningManager = CreateManager(protectionProvider, CreateReturningContext(context));

        Assert.True(returningManager.Verify(_scope, "session-1", firstHash));
        Assert.True(returningManager.Verify(_scope, "session-2", secondHash));
    }

    [Fact]
    public void Revoke_PreventsTheSessionFromBeingResumedAgain()
    {
        // Arrange
        var protectionProvider = new EphemeralDataProtectionProvider();
        var issuingContext = new DefaultHttpContext();
        var hash = CreateManager(protectionProvider, issuingContext).Issue(_scope, "session-1");

        var revoking = CreateReturningContext(issuingContext);
        var revokingManager = CreateManager(protectionProvider, revoking);

        // Act
        revokingManager.Revoke(_scope, "session-1");

        var afterRevoke = CreateReturningContext(revoking);

        // Assert
        Assert.False(CreateManager(protectionProvider, afterRevoke).Verify(_scope, "session-1", hash));
    }

    private static GuestSessionTokenManager CreateManager(IDataProtectionProvider protectionProvider, HttpContext httpContext)
    {
        var accessor = new HttpContextAccessor { HttpContext = httpContext };

        return new GuestSessionTokenManager(accessor, protectionProvider, new CrestApps.OrchardCore.Tests.Telephony.Doubles.StubClock(DateTime.UtcNow));
    }

    // Turns the cookie a response wrote into the cookie the next request sends, which is what a browser does
    // between two visits. When a response set the cookie more than once, the browser keeps the last one.
    private static DefaultHttpContext CreateReturningContext(DefaultHttpContext previous)
    {
        var context = new DefaultHttpContext();

        var setCookie = previous.Response.Headers.SetCookie.LastOrDefault();

        if (!string.IsNullOrEmpty(setCookie))
        {
            context.Request.Headers.Cookie = setCookie.Split(';')[0];
        }

        return context;
    }
}
