using System.Security.Claims;
using CrestApps.OrchardCore.AgenticCommerce;
using CrestApps.OrchardCore.AgenticCommerce.Controllers;
using CrestApps.OrchardCore.AgenticCommerce.Core;
using CrestApps.OrchardCore.AgenticCommerce.Core.Models;
using CrestApps.OrchardCore.AgenticCommerce.Core.Services;
using CrestApps.OrchardCore.Checkout;
using CrestApps.OrchardCore.Checkout.Core.Services;
using CrestApps.OrchardCore.Checkout.Services;
using CrestApps.OrchardCore.AgenticCommerce.Models;
using CrestApps.OrchardCore.AgenticCommerce.Services;
using CrestApps.OrchardCore.AgenticCommerce.Ucp;
using CrestApps.OrchardCore.Core.Services;
using CrestApps.OrchardCore.Orders.Core.Models;
using CrestApps.OrchardCore.Orders.Core.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Moq;
using OrchardCore.Entities;
using OrchardCore.Locking;
using OrchardCore.Locking.Distributed;
using OrchardCore.Modules;
using OrchardCore.Settings;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Tests.AgenticCommerce;

/// <summary>
/// SEC-C17j: an agent's hand-off link gives its checkout to the first browser that opens it. Opened again, by someone
/// else who got the link, it doesn't issue the guest token again and hand them the checkout too.
/// </summary>
public sealed class AgentHandoffClaimTests
{
    private readonly IDataProtectionProvider _protection = new EphemeralDataProtectionProvider();
    // The protector checks expiry against the system clock, so the mock clock must be "now" for the token to open.
    private readonly IClock _clock = Mock.Of<IClock>(clock => clock.UtcNow == DateTime.UtcNow);

    [Fact]
    public async Task Continue_OpenedASecondTime_DoesNotGiveTheCheckoutAgain()
    {
        // Arrange
        var checkout = new AgentCheckout { ItemId = "agent-checkout-1", CheckoutSessionId = "session-1" };
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending, OwnerId = AgentPrincipal.OwnerPrefix + "platform-1" };
        var saves = 0;

        var checkouts = new Mock<IAgentCheckoutStore>();
        checkouts.Setup(store => store.FindByIdAsync(checkout.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(checkout);

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(session);
        sessions.Setup(store => store.SaveAsync(It.IsAny<CheckoutSession>(), It.IsAny<CancellationToken>()))
            .Callback(() => saves++)
            .Returns(Task.CompletedTask);

        var token = new SignedTokenService(_protection, _clock).Protect(AgenticCommerceStorage.HandoffTokenPurpose, checkout.ItemId, TimeSpan.FromDays(2));

        // Act: the buyer opens it and continues, then someone else does.
        await CreateController(checkouts.Object, sessions.Object).ContinuePost(token);

        var claimed = session.GuestTokenHash;

        await CreateController(checkouts.Object, sessions.Object).ContinuePost(token);

        // Assert
        Assert.False(string.IsNullOrEmpty(claimed));
        Assert.Equal(claimed, session.GuestTokenHash);
        Assert.Equal(1, saves);
    }

    /// <summary>
    /// A link preview or a mail scanner fetches the link before the buyer does. That GET must not take the checkout: it
    /// only shows the page whose Continue button, posted by the buyer, gives it.
    /// </summary>
    [Fact]
    public async Task Continue_OpenedByAGet_DoesNotGiveTheCheckout()
    {
        // Arrange
        var checkout = new AgentCheckout { ItemId = "agent-checkout-1", CheckoutSessionId = "session-1" };
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending, OwnerId = AgentPrincipal.OwnerPrefix + "platform-1" };

        var checkouts = new Mock<IAgentCheckoutStore>();
        checkouts.Setup(store => store.FindByIdAsync(checkout.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(checkout);

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(session);

        var token = new SignedTokenService(_protection, _clock).Protect(AgenticCommerceStorage.HandoffTokenPurpose, checkout.ItemId, TimeSpan.FromDays(2));

        // Act
        var result = await CreateController(checkouts.Object, sessions.Object).Continue(token);

        // Assert
        Assert.Equal("Claim", Assert.IsType<ViewResult>(result).ViewName);
        Assert.True(string.IsNullOrEmpty(session.GuestTokenHash));
        Assert.Equal(AgentPrincipal.OwnerPrefix + "platform-1", session.OwnerId);
        sessions.Verify(store => store.SaveAsync(It.IsAny<CheckoutSession>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    /// <summary>
    /// Review 4: a GET carrying ec_version, with embedded checkout on, still gave the checkout away when it couldn't be
    /// embedded and fell back to the ordinary hand-off. That GET shows the page whose Continue button gives it.
    /// </summary>
    [Fact]
    public async Task Continue_OpenedByAGetWithEcVersion_ThatCantBeEmbedded_DoesNotGiveTheCheckout()
    {
        // Arrange: not a UCP checkout, so it can't be embedded.
        var checkout = new AgentCheckout { ItemId = "agent-checkout-1", CheckoutSessionId = "session-1" };
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending, OwnerId = AgentPrincipal.OwnerPrefix + "platform-1" };

        var checkouts = new Mock<IAgentCheckoutStore>();
        checkouts.Setup(store => store.FindByIdAsync(checkout.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(checkout);

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(session);
        sessions.Setup(store => store.GetAsync("session-1", It.IsAny<CheckoutSessionStatus>(), It.IsAny<CancellationToken>())).ReturnsAsync(session);

        var token = new SignedTokenService(_protection, _clock).Protect(AgenticCommerceStorage.HandoffTokenPurpose, checkout.ItemId, TimeSpan.FromDays(2));
        var controller = CreateController(checkouts.Object, sessions.Object, withEmbeddedCheckout: true);
        controller.HttpContext.Request.QueryString = new QueryString("?ec_version=2026-01-11");

        // Act
        var result = await controller.Continue(token);

        // Assert
        Assert.Equal("Claim", Assert.IsType<ViewResult>(result).ViewName);
        Assert.True(string.IsNullOrEmpty(session.GuestTokenHash));
        Assert.Equal(AgentPrincipal.OwnerPrefix + "platform-1", session.OwnerId);
        sessions.Verify(store => store.SaveAsync(It.IsAny<CheckoutSession>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    /// <summary>
    /// SEC-C17j (follow-up): the buyer paid in the browser that claimed the checkout, then opens the link again on their
    /// phone. That browser doesn't own the checkout, so its confirmation would answer 404. It gets a page that says the
    /// order was placed and how to see it, with none of the order's details.
    /// </summary>
    [Fact]
    public async Task Continue_InAnotherBrowserAfterTheOrderWasPlaced_SaysTheOrderIsPlaced()
    {
        // Arrange
        var (checkouts, sessions, token) = Claimed(CheckoutSessionStatus.Completed, ownedByThisBrowser: false);

        // Act
        var result = await CreateController(checkouts, sessions).Continue(token);

        // Assert
        var view = Assert.IsType<ViewResult>(result);

        Assert.Equal("Elsewhere", view.ViewName);
        Assert.Equal(true, view.Model?.GetType().GetProperty("Placed")?.GetValue(view.Model));
    }

    [Fact]
    public async Task Continue_InAnotherBrowserWhileTheCheckoutIsOpen_SaysItIsOpenElsewhere()
    {
        // Arrange
        var (checkouts, sessions, token) = Claimed(CheckoutSessionStatus.Pending, ownedByThisBrowser: false);

        // Act
        var result = await CreateController(checkouts, sessions).Continue(token);

        // Assert
        var view = Assert.IsType<ViewResult>(result);

        Assert.Equal("Elsewhere", view.ViewName);
        Assert.Equal(false, view.Model?.GetType().GetProperty("Placed")?.GetValue(view.Model));
    }

    [Fact]
    public async Task Continue_InTheBrowserThatClaimedIt_AfterTheOrderWasPlaced_ShowsTheConfirmation()
    {
        // Arrange
        var (checkouts, sessions, token) = Claimed(CheckoutSessionStatus.Completed, ownedByThisBrowser: true);

        // Act
        var result = await CreateController(checkouts, sessions).Continue(token);

        // Assert
        Assert.Equal(CheckoutConstants.RouteNames.Confirmation, Assert.IsType<RedirectToRouteResult>(result).RouteName);
    }

    /// <summary>
    /// The checkout and its order are given together. When something else changed the order meanwhile, neither is, and the
    /// page asks to continue again.
    /// </summary>
    [Fact]
    public async Task Continue_WhenTheOrderChangesAtTheSameMoment_GivesNothingAndAsksAgain()
    {
        // Arrange: whatever is saved together with the order fails.
        var checkout = new AgentCheckout { ItemId = "agent-checkout-1", CheckoutSessionId = "session-1", OrderId = "order-1" };
        var pending = new List<string>();
        var saved = new List<string>();

        var checkouts = new Mock<IAgentCheckoutStore>();
        checkouts.Setup(store => store.FindByIdAsync(checkout.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(checkout);

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync("session-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending });
        sessions.Setup(store => store.SaveAsync(It.IsAny<CheckoutSession>(), It.IsAny<CancellationToken>())).Callback(() => pending.Add("claim")).Returns(Task.CompletedTask);

        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(new Order { ItemId = "order-1" });
        orders.Setup(store => store.UpdateAsync(It.IsAny<Order>(), It.IsAny<CancellationToken>())).Callback(() => pending.Add("order")).Returns(ValueTask.CompletedTask);

        var unitOfWork = new Mock<ISession>();
        unitOfWork.Setup(value => value.SaveChangesAsync(It.IsAny<CancellationToken>())).Returns(() =>
        {
            if (pending.Contains("order"))
            {
                return Task.FromException(new ConcurrencyException(new Document()));
            }

            saved.AddRange(pending);
            pending.Clear();

            return Task.CompletedTask;
        });

        var token = new SignedTokenService(_protection, _clock).Protect(AgenticCommerceStorage.HandoffTokenPurpose, checkout.ItemId, TimeSpan.FromDays(2));
        var controller = CreateController(checkouts.Object, sessions.Object, orders: orders.Object, unitOfWork: unitOfWork.Object);
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "buyer-1")], "Test"));

        // Act
        var result = await controller.ContinuePost(token);

        // Assert
        Assert.Empty(saved);
        Assert.Equal("Claim", Assert.IsType<ViewResult>(result).ViewName);
    }

    /// <summary>
    /// A shopper who is signed in can press Continue while their bank asks them to approve the agent's payment. The order that
    /// is being paid is left alone; when that payment fails, the checkout and the order that come after it are theirs.
    /// </summary>
    [Fact]
    public async Task Continue_SignedInWhileTheAgentsPaymentWaits_NotesTheShopperAndLeavesTheOrder()
    {
        // Arrange
        var checkout = new AgentCheckout { ItemId = "agent-checkout-1", CheckoutSessionId = "session-1", OrderId = "order-1" };
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.AwaitingProvider };
        var order = new Order { ItemId = "order-1" };

        var checkouts = new Mock<IAgentCheckoutStore>();
        checkouts.Setup(store => store.FindByIdAsync(checkout.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(checkout);

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(session);

        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync("order-1", It.IsAny<CancellationToken>())).ReturnsAsync(order);

        var token = new SignedTokenService(_protection, _clock).Protect(AgenticCommerceStorage.HandoffTokenPurpose, checkout.ItemId, TimeSpan.FromDays(2));
        var controller = CreateController(checkouts.Object, sessions.Object, orders: orders.Object);
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "buyer-1")], "Test"));

        // Act
        await controller.ContinuePost(token);

        // Assert
        Assert.Equal(("buyer-1", "buyer-1"), (session.OwnerId, checkout.UserId));
        Assert.Null(order.UserId);
        checkouts.Verify(store => store.UpdateAsync(checkout, It.IsAny<CancellationToken>()), Times.Once());
    }

    /// <summary>
    /// A guest signs in after they opened the checkout, and the agent starts another one. In the browser that had the first,
    /// Continue gives it to their account; another one is told that it was opened elsewhere.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Continue_SignedInSinceTheirGuestCheckoutWasReplaced_GivesItToTheAccountInTheSameBrowser(bool inTheSameBrowser)
    {
        // Arrange
        var checkout = new AgentCheckout { ItemId = "agent-checkout-1", CheckoutSessionId = "session-2", BuyersCheckoutSessionId = "session-1", OrderId = "order-2" };
        var session = new CheckoutSession { SessionId = "session-2", Status = CheckoutSessionStatus.Pending };
        var order = new Order { ItemId = "order-2" };

        var checkouts = new Mock<IAgentCheckoutStore>();
        checkouts.Setup(store => store.FindByIdAsync(checkout.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(checkout);

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync("session-2", It.IsAny<CancellationToken>())).ReturnsAsync(session);

        var orders = new Mock<IOrderStore>();
        orders.Setup(store => store.FindByIdAsync("order-2", It.IsAny<CancellationToken>())).ReturnsAsync(order);

        var token = new SignedTokenService(_protection, _clock).Protect(AgenticCommerceStorage.HandoffTokenPurpose, checkout.ItemId, TimeSpan.FromDays(2));
        var controller = CreateController(checkouts.Object, sessions.Object, orders: orders.Object);
        var hash = CreateTokens(inTheSameBrowser ? controller.HttpContext : new DefaultHttpContext()).Issue(CheckoutSessionStore.GuestTokenScope, "session-1");
        controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "buyer-1")], "Test"));
        session.GuestTokenHash = hash;

        // Act
        await controller.ContinuePost(token);

        // Assert
        var buyer = inTheSameBrowser ? "buyer-1" : null;

        Assert.Equal((buyer, buyer, buyer), (session.OwnerId, checkout.UserId, order.UserId));
        Assert.Equal(inTheSameBrowser ? null : hash, session.GuestTokenHash);
    }

    /// <summary>
    /// The page that asks to continue can't be shown in a platform's frame. While the agent's call holds the checkout, the
    /// frame opens the same address again.
    /// </summary>
    [Fact]
    public async Task Continue_InAFrameWhileTheAgentHoldsTheCheckout_OpensTheAddressAgain()
    {
        // Arrange
        var version = UcpConstants.Versions[0];
        var checkout = new AgentCheckout { ItemId = "agent-checkout-1", CheckoutSessionId = "session-1", PlatformId = "platform-1", Protocol = AgenticCommerceConstants.Protocols.Ucp, ProtocolVersion = version };
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending };

        var checkouts = new Mock<IAgentCheckoutStore>();
        checkouts.Setup(store => store.FindByIdAsync(checkout.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(checkout);

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(session);

        var locks = new Mock<IDistributedLock>();
        locks.Setup(value => value.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>())).ReturnsAsync((null, false));

        var token = new SignedTokenService(_protection, _clock).Protect(AgenticCommerceStorage.HandoffTokenPurpose, checkout.ItemId, TimeSpan.FromDays(2));
        var controller = CreateController(checkouts.Object, sessions.Object, withEmbeddedCheckout: true, locks: locks.Object);
        controller.HttpContext.Request.Path = "/agentic-commerce/continue/token";
        controller.HttpContext.Request.QueryString = new QueryString("?ec_version=" + version);

        // Act
        var result = await controller.Continue(token);

        // Assert
        Assert.Equal("/agentic-commerce/continue/token?ec_version=" + version, Assert.IsType<LocalRedirectResult>(result).Url);
        Assert.Null(session.GuestTokenHash);
    }

    /// <summary>
    /// The agent can change the items while the frame waits for the checkout, which gives it another store checkout. The
    /// frame gets that one, not the one before.
    /// </summary>
    [Fact]
    public async Task Continue_InAFrameWhileTheAgentChangesTheCheckout_GivesTheNewOne()
    {
        // Arrange: the agent's call lets the checkout go with another store checkout.
        var version = UcpConstants.Versions[0];
        var storeCheckoutId = "session-1";
        var first = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending };
        var next = new CheckoutSession { SessionId = "session-2", Status = CheckoutSessionStatus.Pending };

        var checkouts = new Mock<IAgentCheckoutStore>();
        checkouts.Setup(store => store.FindByIdAsync("agent-checkout-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new AgentCheckout { ItemId = "agent-checkout-1", CheckoutSessionId = storeCheckoutId, PlatformId = "platform-1", Protocol = AgenticCommerceConstants.Protocols.Ucp, ProtocolVersion = version });

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(first);
        sessions.Setup(store => store.GetAsync("session-2", It.IsAny<CancellationToken>())).ReturnsAsync(next);

        var locks = new Mock<IDistributedLock>();
        locks.Setup(value => value.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .Callback(() => storeCheckoutId = "session-2")
            .ReturnsAsync((Mock.Of<ILocker>(), true));

        var token = new SignedTokenService(_protection, _clock).Protect(AgenticCommerceStorage.HandoffTokenPurpose, "agent-checkout-1", TimeSpan.FromDays(2));
        var controller = CreateController(checkouts.Object, sessions.Object, withEmbeddedCheckout: true, locks: locks.Object);
        controller.HttpContext.Request.QueryString = new QueryString("?ec_version=" + version);

        // Act
        await controller.Continue(token);

        // Assert
        Assert.False(string.IsNullOrEmpty(next.GuestTokenHash));
        Assert.Null(first.GuestTokenHash);
    }

    /// <summary>
    /// The agent can change the items right after the buyer took the checkout over, which gives it another store checkout.
    /// That one isn't given yet, so the page asks to continue again.
    /// </summary>
    [Fact]
    public async Task Continue_WhenTheAgentReplacesTheCheckoutRightAfter_AsksAgain()
    {
        // Arrange
        var given = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending };
        var next = new CheckoutSession { SessionId = "session-2", Status = CheckoutSessionStatus.Pending };

        var checkouts = new Mock<IAgentCheckoutStore>();
        checkouts.SetupSequence(store => store.FindByIdAsync("agent-checkout-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AgentCheckout { ItemId = "agent-checkout-1", CheckoutSessionId = "session-1" })
            .ReturnsAsync(new AgentCheckout { ItemId = "agent-checkout-1", CheckoutSessionId = "session-2" });

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(given);
        sessions.Setup(store => store.GetAsync("session-2", It.IsAny<CancellationToken>())).ReturnsAsync(next);

        var token = new SignedTokenService(_protection, _clock).Protect(AgenticCommerceStorage.HandoffTokenPurpose, "agent-checkout-1", TimeSpan.FromDays(2));

        // Act
        var result = await CreateController(checkouts.Object, sessions.Object).ContinuePost(token);

        // Assert
        Assert.False(string.IsNullOrEmpty(given.GuestTokenHash));
        Assert.Equal("Claim", Assert.IsType<ViewResult>(result).ViewName);
    }

    /// <summary>
    /// A platform's page can load its frame twice in a row. Both loads find the checkout free; the one that waits for the
    /// other gets it, as its answer is sent last. The first one's token then opens nothing. The first load noted on the agent
    /// checkout that a frame has it, so this one leaves that alone: the first load's page may be reading it.
    /// </summary>
    [Fact]
    public async Task Continue_InAFrameLoadedTwiceAtOnce_GivesTheCheckoutToTheLastLoad()
    {
        // Arrange: while this load waits for the lock, the other one gets the checkout.
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending };
        var first = CreateTokens(new DefaultHttpContext());
        var checkouts = new Mock<IAgentCheckoutStore>();
        var controller = CreateFramedController(session, whileWaiting: checkout =>
        {
            checkout.FramedCheckoutSessionId = "session-1";
            session.GuestTokenHash = first.Issue(CheckoutSessionStore.GuestTokenScope, "session-1");
        }, out var token, checkouts: checkouts);

        // Act
        await controller.Continue(token);

        // Assert
        Assert.True(CreateTokens(controller.HttpContext).Verify(CheckoutSessionStore.GuestTokenScope, "session-1", session.GuestTokenHash));
        Assert.False(first.Verify(CheckoutSessionStore.GuestTokenScope, "session-1", session.GuestTokenHash));
        checkouts.Verify(store => store.UpdateAsync(It.IsAny<AgentCheckout>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    /// <summary>
    /// A load that starts after the checkout was given takes nothing, and doesn't wait for the agent's call to end.
    /// </summary>
    [Fact]
    public async Task Continue_InAFrameLoadedAfterTheCheckoutWasGiven_TakesNothing()
    {
        // Arrange
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending, GuestTokenHash = "of-the-browser-that-has-it" };
        var locks = new Mock<IDistributedLock>();
        var controller = CreateFramedController(session, whileWaiting: checkout => checkout.FramedCheckoutSessionId = "session-1", out var token, locks: locks);

        // Act
        var result = await controller.Continue(token);

        // Assert
        locks.Verify(value => value.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()), Times.Never());
        Assert.Equal("Elsewhere", Assert.IsType<ViewResult>(result).ViewName);
        Assert.Equal("of-the-browser-that-has-it", session.GuestTokenHash);
    }

    /// <summary>
    /// A guest who presses Continue while a frame waits keeps the checkout.
    /// </summary>
    [Fact]
    public async Task Continue_InAFrameThatWaited_LeavesWhatAGuestTookWithContinue()
    {
        // Arrange
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending };
        var controller = CreateFramedController(session, whileWaiting: _ => session.GuestTokenHash = "of-the-guest-who-continued", out var token);

        // Act
        var result = await controller.Continue(token);

        // Assert
        Assert.Equal("Elsewhere", Assert.IsType<ViewResult>(result).ViewName);
        Assert.Equal("of-the-guest-who-continued", session.GuestTokenHash);
    }

    /// <summary>
    /// The agent paid before any browser opened the checkout. The frame's guest gets it, and the agent checkout is left alone:
    /// the platform's call may still be saving the proof of the payment there.
    /// </summary>
    [Fact]
    public async Task Continue_InAFrameOfAPaidCheckout_LeavesTheAgentCheckoutAlone()
    {
        // Arrange
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Completed };
        var checkouts = new Mock<IAgentCheckoutStore>();
        var controller = CreateFramedController(session, whileWaiting: _ => { }, out var token, checkouts: checkouts);

        // Act
        await controller.Continue(token);

        // Assert
        Assert.False(string.IsNullOrEmpty(session.GuestTokenHash));
        checkouts.Verify(store => store.UpdateAsync(It.IsAny<AgentCheckout>(), It.IsAny<CancellationToken>()), Times.Never());
    }

    /// <summary>
    /// What was given to a signed-in shopper while the frame waited, or is being paid, is never taken from them. Nor is a
    /// checkout a guest got when the person in the frame is signed in, whose own loads need no token.
    /// </summary>
    [Theory]
    [InlineData("buyer-1", null, CheckoutSessionStatus.Pending, false)]
    [InlineData("buyer-1", null, CheckoutSessionStatus.Pending, true)]
    [InlineData(null, "of-the-browser-that-has-it", CheckoutSessionStatus.AwaitingProvider, false)]
    [InlineData(null, "of-the-browser-that-has-it", CheckoutSessionStatus.Completed, false)]
    [InlineData(null, "of-the-browser-that-has-it", CheckoutSessionStatus.Pending, true)]
    public async Task Continue_InAFrameThatWaited_LeavesACheckoutThatIsSomebodys(string ownerId, string tokenHash, CheckoutSessionStatus status, bool isSignedIn)
    {
        // Arrange
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending };
        var controller = CreateFramedController(session, whileWaiting: checkout =>
        {
            checkout.FramedCheckoutSessionId = "session-1";
            (session.OwnerId, session.GuestTokenHash, session.Status) = (ownerId, tokenHash, status);
        }, out var token);

        if (isSignedIn)
        {
            controller.HttpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "somebody")], "Test"));
        }

        // Act
        await controller.Continue(token);

        // Assert
        Assert.Equal((ownerId, tokenHash), (session.OwnerId, session.GuestTokenHash));
    }

    /// <summary>
    /// The load that waited has the token that counts, so its answer has to be sent last: a frame keeps the lock until its
    /// answer is sent. Continue lets it go at once.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Continue_InAFrame_KeepsTheLockUntilItsAnswerIsSent(bool framed)
    {
        // Arrange
        var session = new CheckoutSession { SessionId = "session-1", Status = CheckoutSessionStatus.Pending };
        var response = new CompletableResponseFeature();
        var isReleased = false;
        var locker = new Mock<ILocker>();
        locker.Setup(value => value.DisposeAsync()).Callback(() => isReleased = true).Returns(ValueTask.CompletedTask);
        var controller = CreateFramedController(session, whileWaiting: _ => { }, out var token, locker.Object);

        controller.HttpContext.Features.Set<IHttpResponseFeature>(response);

        // Act
        await (framed ? controller.Continue(token) : controller.ContinuePost(token));

        var isReleasedBeforeTheAnswer = isReleased;

        await response.CompleteAsync();

        // Assert
        Assert.False(string.IsNullOrEmpty(session.GuestTokenHash));
        Assert.Equal(!framed, isReleasedBeforeTheAnswer);
        Assert.True(isReleased);
    }

    // A guest's load of a platform's frame, during which something else happens to the store checkout before it has the lock.
    private AgentHandoffController CreateFramedController(CheckoutSession session, Action<AgentCheckout> whileWaiting, out string token, ILocker locker = null, Mock<IDistributedLock> locks = null, Mock<IAgentCheckoutStore> checkouts = null)
    {
        var version = UcpConstants.Versions[0];
        var checkout = new AgentCheckout { ItemId = "agent-checkout-1", CheckoutSessionId = session.SessionId, PlatformId = "platform-1", Protocol = AgenticCommerceConstants.Protocols.Ucp, ProtocolVersion = version };
        checkouts ??= new Mock<IAgentCheckoutStore>();
        checkouts.Setup(store => store.FindByIdAsync(checkout.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(checkout);

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync(session.SessionId, It.IsAny<CancellationToken>())).ReturnsAsync(session);

        locks ??= new Mock<IDistributedLock>();
        locks.Setup(value => value.TryAcquireLockAsync(It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<TimeSpan?>()))
            .Callback(() => whileWaiting(checkout))
            .ReturnsAsync((locker ?? Mock.Of<ILocker>(), true));

        token = new SignedTokenService(_protection, _clock).Protect(AgenticCommerceStorage.HandoffTokenPurpose, "agent-checkout-1", TimeSpan.FromDays(2));

        var controller = CreateController(checkouts.Object, sessions.Object, withEmbeddedCheckout: true, locks: locks.Object);
        controller.HttpContext.Request.QueryString = new QueryString("?ec_version=" + version);

        return controller;
    }

    // The tokens one browser holds. HttpContextAccessor would share one request between all of them.
    private GuestSessionTokenManager CreateTokens(HttpContext httpContext)
        => new(Mock.Of<IHttpContextAccessor>(accessor => accessor.HttpContext == httpContext), _protection, _clock);

    // A checkout the buyer's first browser already claimed: it has a guest token, and only that browser holds it.
    private (IAgentCheckoutStore Checkouts, ICheckoutSessionStore Sessions, string Token) Claimed(CheckoutSessionStatus status, bool ownedByThisBrowser)
    {
        var checkout = new AgentCheckout { ItemId = "agent-checkout-1", CheckoutSessionId = "session-1" };
        var session = new CheckoutSession { SessionId = "session-1", Status = status, GuestTokenHash = "claimed-by-the-first-browser" };

        var checkouts = new Mock<IAgentCheckoutStore>();
        checkouts.Setup(store => store.FindByIdAsync(checkout.ItemId, It.IsAny<CancellationToken>())).ReturnsAsync(checkout);

        var sessions = new Mock<ICheckoutSessionStore>();
        sessions.Setup(store => store.GetAsync("session-1", It.IsAny<CancellationToken>())).ReturnsAsync(session);

        // The ownership-checked read finds the checkout only for the browser that holds its token.
        sessions.Setup(store => store.GetAsync("session-1", It.IsAny<CheckoutSessionStatus>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ownedByThisBrowser ? session : null);

        var token = new SignedTokenService(_protection, _clock).Protect(AgenticCommerceStorage.HandoffTokenPurpose, checkout.ItemId, TimeSpan.FromDays(2));

        return (checkouts.Object, sessions.Object, token);
    }

    private AgentHandoffController CreateController(IAgentCheckoutStore checkouts, ICheckoutSessionStore sessions, bool withEmbeddedCheckout = false, IOrderStore orders = null, ISession unitOfWork = null, IDistributedLock locks = null)
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();

        if (withEmbeddedCheckout)
        {
            // Only CanEmbedAsync runs: a UCP checkout of this platform may be embedded, any other may not.
            var site = new SiteSettings();
            site.Put(new AgenticCommerceSettings { AllowEmbeddedCheckout = true });
            var siteService = Mock.Of<ISiteService>(service => service.GetSiteSettingsAsync() == Task.FromResult<ISite>(site));
            var platforms = new Mock<IAgentPlatformStore>();
            platforms.Setup(store => store.FindByIdAsync("platform-1", It.IsAny<CancellationToken>()))
                .ReturnsAsync(new AgentPlatform { ItemId = "platform-1", Protocols = [AgenticCommerceConstants.Protocols.Ucp], EmbeddedCheckoutOrigins = ["https://agent.example"] });

            Microsoft.Extensions.DependencyInjection.ServiceCollectionServiceExtensions.AddSingleton(services, new EmbeddedCheckoutService(new EmbeddedCheckoutPolicy(siteService, platforms.Object, linkGenerator: null, _clock), null, platforms.Object, null, null, null, null, null, null, null, null, _clock, Microsoft.Extensions.Logging.Abstractions.NullLogger<EmbeddedCheckoutService>.Instance));
        }

        var httpContext = new DefaultHttpContext { RequestServices = Microsoft.Extensions.DependencyInjection.ServiceCollectionContainerBuilderExtensions.BuildServiceProvider(services) };
        var accessor = new HttpContextAccessor { HttpContext = httpContext };
        var controller = new AgentHandoffController(
            new AgentSiteUrls(accessor, Mock.Of<ISiteService>(), new SignedTokenService(_protection, _clock)),
            checkouts,
            sessions,
            orders ?? Mock.Of<IOrderStore>(),
            new GuestSessionTokenManager(accessor, _protection, _clock),
            Mock.Of<ICheckoutEngine>(engine => engine.TryCompleteAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()) == Task.FromResult(new CheckoutCompletionResult())),
            Mock.Of<CrestApps.OrchardCore.Throttling.IAttemptLimiter>(limiter => limiter.AcquireAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()) == Task.FromResult(new CrestApps.OrchardCore.Throttling.AttemptLimitResult(true, 1, TimeSpan.Zero))),
            unitOfWork ?? Mock.Of<ISession>(),
            locks ?? new LocalLock(Microsoft.Extensions.Logging.Abstractions.NullLogger<LocalLock>.Instance));

        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.Url = Mock.Of<IUrlHelper>();
        controller.TempData = Mock.Of<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataDictionary>();

        return controller;
    }

    private sealed class CompletableResponseFeature : HttpResponseFeature
    {
        private readonly List<Func<Task>> _whenCompleted = [];

        public override void OnCompleted(Func<object, Task> callback, object state)
            => _whenCompleted.Add(() => callback(state));

        public async Task CompleteAsync()
        {
            foreach (var callback in _whenCompleted)
            {
                await callback();
            }
        }
    }
}
